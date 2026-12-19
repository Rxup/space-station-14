using System.Numerics;
using Content.Shared.Backmen.CCVar;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Components;
using Content.Shared.Tag;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.ReBELL.Reflection;

/// <summary>
///     ReBELL 2: отражения игроков и мобов в окнах.
///     У каждого видимого моба держим четыре невидимые копии (север/юг/запад/восток).
///     Копия проявляется, только когда её тайл — окно; поперёк стекла она зафиксирована по центру
///     тайла, а вдоль стекла едет за мобом, поэтому не вылезает за раму и не прыгает.
/// </summary>
public sealed partial class WindowReflectionSystem : EntitySystem
{
    private static readonly ProtoId<TagPrototype> WindowTag = "Window";
    private static readonly EntProtoId ReflectionProto = "WindowReflection";

    /// <summary>Смещения копий вокруг моба в тайлах: север, юг, восток, запад.</summary>
    private static readonly Vector2i[] Directions =
    {
        new(0, 1),
        new(0, -1),
        new(1, 0),
        new(-1, 0),
    };

    private const int CopiesPerSource = 4;
    private const int MaxSources = 16;
    private const float MaxAlpha = 0.8f;
    private const float FadeSpeed = 6f;

    /// <summary>Дальше этого от локального игрока отражения не считаем.</summary>
    private const float MaxDistance = 16f;

    private static readonly TimeSpan SearchInterval = TimeSpan.FromSeconds(0.1);
    private static readonly TimeSpan CopyInterval = TimeSpan.FromSeconds(0.4);

    private static readonly Color GlassTint = new(0.75f, 0.85f, 1f);

    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly Dictionary<EntityUid, SourceSet> _sets = new();
    private readonly List<(EntityUid Source, float Distance)> _candidates = new();
    private readonly HashSet<EntityUid> _processed = new();
    private readonly List<EntityUid> _toRelease = new();
    private readonly Stack<EntityUid> _free = new();

    private TimeSpan _nextSearch;

    private sealed class SourceSet
    {
        public EntityUid Source;
        public readonly List<ReflectionEntry> Entries = new();
    }

    private sealed class ReflectionEntry
    {
        public EntityUid Reflection;
        public Vector2i Direction;
        public Vector2i WindowTile;
        public bool VerticalGlass;
        public TimeSpan NextCopy;
        public float Alpha;
        public float TargetAlpha;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_cfg.GetCVar(CCVars.ReBELLReflectionsEnabled))
        {
            ReleaseAll();
            return;
        }

        Fade(frameTime);
        UpdatePositions(frameTime);

        var now = _timing.CurTime;
        if (now < _nextSearch)
            return;

        _nextSearch = now + SearchInterval;

        if (_player.LocalEntity is not { } local || !TryComp(local, out TransformComponent? localXform))
        {
            ReleaseAll();
            return;
        }

        var max = Math.Clamp(_cfg.GetCVar(CCVars.ReBELLReflectionsMax), 0, MaxSources);
        if (max == 0)
        {
            ReleaseAll();
            return;
        }

        var localPos = _xform.GetWorldPosition(localXform);

        _candidates.Clear();
        var query = EntityQueryEnumerator<SpriteComponent, TransformComponent, MobStateComponent>();
        while (query.MoveNext(out var uid, out var sprite, out var xform, out _))
        {
            if (!sprite.Visible || xform.GridUid is null || HasComp<GhostComponent>(uid))
                continue;

            var distance = (_xform.GetWorldPosition(xform) - localPos).Length();
            if (distance > MaxDistance)
                continue;

            _candidates.Add((uid, distance));
        }

        _candidates.Sort((a, b) => a.Distance.CompareTo(b.Distance));

        _processed.Clear();
        var shown = 0;

        foreach (var (source, _) in _candidates)
        {
            if (shown >= max)
                break;

            if (!TryUpdateSource(source, now))
                continue;

            _processed.Add(source);
            shown++;
        }

        _toRelease.Clear();
        foreach (var uid in _sets.Keys)
        {
            if (!_processed.Contains(uid))
                _toRelease.Add(uid);
        }

        foreach (var uid in _toRelease)
            ReleaseSource(uid);
    }

    private bool TryUpdateSource(EntityUid source, TimeSpan now)
    {
        if (!TryComp(source, out TransformComponent? xform) || xform.GridUid is not { } gridUid)
            return false;

        if (!TryComp(gridUid, out MapGridComponent? grid))
            return false;

        var playerTile = _map.LocalToTile(gridUid, grid, xform.Coordinates);

        var set = EnsureSet(source);

        foreach (var entry in set.Entries)
        {
            var windowTile = playerTile + entry.Direction;
            var hasWindow = HasWindowAt(gridUid, grid, windowTile);
            entry.TargetAlpha = hasWindow ? MaxAlpha : 0f;

            if (!hasWindow)
                continue;

            if (entry.WindowTile != windowTile)
            {
                entry.WindowTile = windowTile;
                entry.VerticalGlass = IsVerticalGlass(gridUid, grid, windowTile, entry.Direction);
            }

            if (now < entry.NextCopy)
                continue;

            CopyAppearance(source, entry.Reflection, entry.Alpha);
            entry.NextCopy = now + CopyInterval;
        }

        return true;
    }

    /// <summary>
    ///     Позиция обновляется каждый кадр, а не раз в 0.1 с — иначе копия «шагает» по 10 раз в секунду.
    /// </summary>
    private void UpdatePositions(float frameTime)
    {
        if (_sets.Count == 0)
            return;

        foreach (var set in _sets.Values)
        {
            if (!TryComp(set.Source, out TransformComponent? xform) || xform.GridUid is not { } gridUid)
                continue;

            if (!TryComp(gridUid, out MapGridComponent? grid))
                continue;

            var playerLocal = _map.WorldToLocal(gridUid, grid, _xform.GetWorldPosition(xform));
            var rotation = _xform.GetWorldRotation(xform);

            foreach (var entry in set.Entries)
            {
                if (entry.TargetAlpha <= 0f)
                    continue;

                var windowCenter = _map.GridTileToLocal(gridUid, grid, entry.WindowTile).Position;
                var position = entry.VerticalGlass
                    ? new Vector2(windowCenter.X, playerLocal.Y + entry.Direction.Y)
                    : new Vector2(playerLocal.X + entry.Direction.X, windowCenter.Y);

                _xform.SetCoordinates(entry.Reflection, new EntityCoordinates(gridUid, position));
                _xform.SetWorldRotation(entry.Reflection, rotation);
            }
        }
    }

    private SourceSet EnsureSet(EntityUid source)
    {
        if (!_sets.TryGetValue(source, out var set))
        {
            set = new SourceSet { Source = source };
            _sets[source] = set;
        }

        while (set.Entries.Count < CopiesPerSource)
        {
            set.Entries.Add(new ReflectionEntry
            {
                Reflection = TakeReflection(),
                Direction = Directions[set.Entries.Count % Directions.Length],
            });
        }

        return set;
    }

    /// <summary>
    ///     Вертикальное стекло — окна стоят друг над другом (или моб подошёл сбоку).
    /// </summary>
    private bool IsVerticalGlass(EntityUid gridUid, MapGridComponent grid, Vector2i windowTile, Vector2i approach)
    {
        if (HasWindowAt(gridUid, grid, windowTile + new Vector2i(0, 1))
            || HasWindowAt(gridUid, grid, windowTile + new Vector2i(0, -1)))
        {
            return true;
        }

        if (HasWindowAt(gridUid, grid, windowTile + new Vector2i(1, 0))
            || HasWindowAt(gridUid, grid, windowTile + new Vector2i(-1, 0)))
        {
            return false;
        }

        return approach.X != 0;
    }

    private void Fade(float frameTime)
    {
        if (_sets.Count == 0)
            return;

        var lerp = Math.Clamp(frameTime * FadeSpeed, 0f, 1f);

        foreach (var set in _sets.Values)
        {
            foreach (var entry in set.Entries)
            {
                if (Math.Abs(entry.Alpha - entry.TargetAlpha) < 0.01f)
                    entry.Alpha = entry.TargetAlpha;
                else
                    entry.Alpha = MathHelper.Lerp(entry.Alpha, entry.TargetAlpha, lerp);

                if (!TryComp(entry.Reflection, out SpriteComponent? sprite))
                    continue;

                if (entry.Alpha <= 0.01f)
                {
                    _sprite.SetVisible((entry.Reflection, sprite), false);
                    continue;
                }

                _sprite.SetVisible((entry.Reflection, sprite), true);
                _sprite.SetColor((entry.Reflection, sprite), GlassTint.WithAlpha(entry.Alpha));
            }
        }
    }

    private void CopyAppearance(EntityUid player, EntityUid reflection, float alpha)
    {
        if (!TryComp(player, out SpriteComponent? playerSprite)
            || !TryComp(reflection, out SpriteComponent? reflectionSprite))
        {
            return;
        }

        _sprite.CopySprite((player, playerSprite), (reflection, reflectionSprite));

        // Ниже стен и окон: стена/рама перекрывают копию, а сквозь стекло она видна.
        _sprite.SetDrawDepth((reflection, reflectionSprite), (int) DrawDepth.FloorObjects);

        // CopySprite копирует цвет игрока (обычно белый) — сразу возвращаем тинт и альфу.
        _sprite.SetColor((reflection, reflectionSprite), GlassTint.WithAlpha(alpha));
        _sprite.SetVisible((reflection, reflectionSprite), alpha > 0.01f);
    }

    private bool HasWindowAt(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntities(gridUid, grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (_tags.HasTag(uid.Value, WindowTag))
                return true;
        }

        return false;
    }

    private EntityUid TakeReflection()
    {
        if (_free.Count > 0)
        {
            var pooled = _free.Pop();
            if (TryComp(pooled, out SpriteComponent? sprite))
                _sprite.SetVisible((pooled, sprite), true);
            return pooled;
        }

        var coords = _player.LocalEntity is { } local && TryComp(local, out TransformComponent? xform)
            ? xform.Coordinates
            : EntityCoordinates.Invalid;

        var reflection = SpawnAttachedTo(ReflectionProto.Id, coords);
        EnsureComp<WindowReflectionComponent>(reflection);
        return reflection;
    }

    private void ReleaseSource(EntityUid source)
    {
        if (!_sets.Remove(source, out var set))
            return;

        foreach (var entry in set.Entries)
        {
            if (TryComp(entry.Reflection, out SpriteComponent? sprite))
                _sprite.SetVisible((entry.Reflection, sprite), false);

            _free.Push(entry.Reflection);
        }
    }

    private void ReleaseAll()
    {
        if (_sets.Count == 0)
            return;

        _toRelease.Clear();
        _toRelease.AddRange(_sets.Keys);

        foreach (var uid in _toRelease)
            ReleaseSource(uid);
    }
}
