using System.Linq;
using System.Numerics;
using Content.Server.Forensics;
using Content.Shared.Backmen.CCVar;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Forensics.Components;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.ReBELL.Gore;
using Content.Shared.Tag;
using Content.Shared.Timing;
using Content.Shared.Wall;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.ReBELL.Gore;

/// <summary>
///     ReBELL 2: остаточные брызги крови на стенах.
///     Триггер — физический урон по существу с кровью; след спавнится по образцу плакатов
///     (обычная сущность на тайле стены), стирается мокрой тряпкой или шваброй.
/// </summary>
public sealed partial class BloodSplatterSystem : EntitySystem
{
    private static readonly EntProtoId SplatterProto = "BloodSplatterWall";
    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private static readonly ProtoId<TagPrototype> WindowTag = "Window";
    private static readonly ProtoId<ReagentPrototype> WaterReagent = "Water";

    private const float MaxWallDistance = 2f;
    private const float WallConeCos = 0.258819f; // cos(75°)
    private const int MaxStainsPerTile = 3;
    private const float MinDamage = 4f;
    private const float BaseChance = 0.4f;
    private const float RollCooldownSeconds = 0.35f;
    private const float WipeRadius = 0.75f;
    private const float WipeWaterPerStain = 1f;
    private const float StainScanRadius = 0.6f;

    private static readonly TimeSpan StainLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan RollMemory = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan RollCooldown = TimeSpan.FromSeconds(RollCooldownSeconds);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popups = default!;
    [Dependency] private UseDelaySystem _useDelay = default!;

    private readonly Dictionary<EntityUid, TimeSpan> _lastRoll = new();
    private readonly HashSet<Entity<BloodSplatterComponent>> _stainBuffer = new();
    private float _ttlTimer;

    public override void Initialize()
    {
        base.Initialize();

        // Универсальный хук: поднимается на любое изменение урона у любого DamageableComponent,
        // в отличие от DamageDealtEvent (только backmen damage-model) и DamageChangedEvent,
        // который уже занят SharedBloodstreamSystem — на пару (компонент, событие) бывает только
        // один подписчик.
        SubscribeLocalEvent<BloodstreamComponent, BeforeDamageChangedEvent>(OnBeforeDamageChanged);

        SubscribeLocalEvent<BloodSplatterComponent, InteractUsingEvent>(OnSplatterInteract);
    }

    private void OnBeforeDamageChanged(Entity<BloodstreamComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (args.Cancelled)
            return;

        TrySplatter(ent, args.Damage, args.Origin);
    }

    private void TrySplatter(Entity<BloodstreamComponent> ent, DamageSpecifier damage, EntityUid? origin)
    {
        if (_cfg.GetCVar(CCVars.ReBELLGoreIntensity) < 1)
            return;

        var physical = GetPhysicalDamage(damage);
        if (physical < MinDamage)
            return;

        // Троттлинг: один бросок на сущность за 0.35 с — очередь попаданий не превращается
        // в очередь следов, и одновременно это защита от дублей на одно и то же попадание.
        var now = _timing.CurTime;
        if (_lastRoll.TryGetValue(ent, out var last) && now - last < RollCooldown)
            return;

        _lastRoll[ent] = now;

        if (origin is not { } originUid
            || !TryComp<TransformComponent>(originUid, out var originXform)
            || !TryComp<TransformComponent>(ent, out var victimXform)
            || victimXform.GridUid is not { } gridUid
            || !TryComp<MapGridComponent>(gridUid, out var grid))
        {
            return;
        }

        var victimPos = _xform.GetWorldPosition(victimXform);
        var originPos = _xform.GetWorldPosition(originXform);
        var delta = victimPos - originPos;
        if (delta.LengthSquared() < 0.001f)
            return;

        var hitDir = delta.Normalized();
        var chance = BaseChance * Math.Clamp(physical.Float() / 10f, 0.5f, 1.5f);
        if (!_random.Prob(chance))
            return;

        if (!TryPickWallTile(gridUid, grid, victimXform, victimPos, hitDir, out var wallTile, out var wallPos))
            return;

        SpawnStain(ent, gridUid, grid, wallTile, wallPos, victimPos, now);
    }

    /// <summary>
    ///     Ищет ближайший тайл стены в радиусе 2 тайлов и в конусе 75° от направления удара.
    /// </summary>
    private bool TryPickWallTile(
        EntityUid gridUid,
        MapGridComponent grid,
        TransformComponent victimXform,
        Vector2 victimPos,
        Vector2 hitDir,
        out Vector2i bestTile,
        out Vector2 bestWallPos)
    {
        bestTile = default;
        bestWallPos = default;

        var victimTile = _map.LocalToTile(gridUid, grid, victimXform.Coordinates);
        var found = false;
        var bestDistance = float.MaxValue;

        for (var dx = -2; dx <= 2; dx++)
        {
            for (var dy = -2; dy <= 2; dy++)
            {
                if (dx == 0 && dy == 0)
                    continue;

                var tile = victimTile + new Vector2i(dx, dy);
                if (!TryGetSurface(gridUid, grid, tile, out var surfaceUid))
                    continue;

                var wallPos = _xform.GetWorldPosition(surfaceUid);
                var toWall = wallPos - victimPos;
                var distance = toWall.Length();
                if (distance < 0.01f || distance > MaxWallDistance)
                    continue;

                if (Vector2.Dot(toWall / distance, hitDir) < WallConeCos)
                    continue;

                if (TileHasWallMount(gridUid, grid, tile, surfaceUid))
                    continue;

                // Узкие (quarter) окна рисуются на глубине Mobs и всё равно перекроют кровь,
                // а кликнуть по ним нельзя — не плодим невидимые следы.
                if (_tags.HasTag(surfaceUid, WindowTag) && IsQuarterWindow(surfaceUid))
                    continue;

                var tileCoords = _map.GridTileToLocal(gridUid, grid, tile);
                if (CountStains(tileCoords) >= MaxStainsPerTile)
                    continue;

                if (distance >= bestDistance)
                    continue;

                bestDistance = distance;
                bestTile = tile;
                bestWallPos = wallPos;
                found = true;
            }
        }

        return found;
    }

    /// <summary>
    ///     Ищет поверхность, на которую может попасть кровь: стену (тег Wall) или окно (тег Window).
    /// </summary>
    private bool TryGetSurface(EntityUid gridUid, MapGridComponent grid, Vector2i tile, out EntityUid surface)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(gridUid, grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            var candidate = uid.Value;
            if (!_tags.HasTag(candidate, WallTag) && !_tags.HasTag(candidate, WindowTag))
                continue;

            surface = candidate;
            return true;
        }

        surface = EntityUid.Invalid;
        return false;
    }

    /// <summary>
    ///     Плакаты, таблички и прочие wall-mount'ы рисуются выше брызг и просто перекроют их,
    ///     поэтому такие тайлы пропускаем. Сама поверхность (окно тоже wall-mount) не считается.
    /// </summary>
    private bool TileHasWallMount(EntityUid gridUid, MapGridComponent grid, Vector2i tile, EntityUid surface)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(gridUid, grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            var candidate = uid.Value;
            if (candidate == surface)
                continue;

            if (HasComp<WallMountComponent>(candidate))
                return true;
        }

        return false;
    }

    /// <summary>
    ///     Узкое (quarter) окно: коллайдер занимает меньше половины тайла. Такие окна рисуются
    ///     на глубине Mobs, поэтому кровь под ними не видна и не кликается.
    /// </summary>
    private bool IsQuarterWindow(EntityUid surface)
    {
        if (!TryComp<FixturesComponent>(surface, out var fixtures))
            return false;

        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (fixture.Shape is not PhysShapeAabb aabb)
                continue;

            var bounds = aabb.LocalBounds;
            if (bounds.Width * bounds.Height < 0.5f)
                return true;
        }

        return false;
    }

    private int CountStains(EntityCoordinates coords)
    {
        _stainBuffer.Clear();
        _lookup.GetEntitiesInRange(coords, StainScanRadius, _stainBuffer, LookupFlags.Uncontained);
        return _stainBuffer.Count;
    }

    private void SpawnStain(
        Entity<BloodstreamComponent> victim,
        EntityUid gridUid,
        MapGridComponent grid,
        Vector2i tile,
        Vector2 wallPos,
        Vector2 victimPos,
        TimeSpan now)
    {
        var coords = _map.GridTileToLocal(gridUid, grid, tile);
        var rotation = Angle.FromWorldVec(victimPos - wallPos);

        var stain = SpawnAttachedTo(SplatterProto.Id, coords, rotation: rotation);

        var comp = EnsureComp<BloodSplatterComponent>(stain);
        comp.SpawnedAt = now;
        comp.Color = GetBloodColor(victim);
        comp.Dna = GetBloodDna(victim);
        comp.Reagents = GetBloodSample(victim);
        Dirty(stain, comp);

        if (comp.Dna is { } dnaString)
            EnsureComp<ForensicsComponent>(stain).DNAs.Add(dnaString);
    }

    private Color GetBloodColor(Entity<BloodstreamComponent> ent)
    {
        if (_solutions.ResolveSolution(ent.Owner, ent.Comp.BloodSolutionName, ref ent.Comp.BloodSolution, out var blood)
            && blood.Contents.Count > 0)
        {
            return _proto.Index<ReagentPrototype>(blood.Contents[0].Reagent.Prototype).SubstanceColor;
        }

        if (ent.Comp.BloodReferenceSolution.Contents.Count > 0)
        {
            return _proto
                .Index<ReagentPrototype>(ent.Comp.BloodReferenceSolution.Contents[0].Reagent.Prototype)
                .SubstanceColor;
        }

        return Color.FromHex("#8A0303");
    }

    /// <summary>
    ///     ДНК берём из данных реагента крови (как у лужи), иначе — из <see cref="DnaComponent"/>.
    /// </summary>
    private string? GetBloodDna(Entity<BloodstreamComponent> ent)
    {
        if (_solutions.ResolveSolution(ent.Owner, ent.Comp.BloodSolutionName, ref ent.Comp.BloodSolution, out var blood))
        {
            foreach (var content in blood.Contents)
            {
                if (content.Reagent.Data is not { } data)
                    continue;

                foreach (var reagentData in data)
                {
                    if (reagentData is DnaData dna && !string.IsNullOrEmpty(dna.DNA))
                        return dna.DNA;
                }
            }
        }

        return TryComp<DnaComponent>(ent, out var dnaComp) ? dnaComp.DNA : null;
    }

    private Solution? GetBloodSample(Entity<BloodstreamComponent> ent)
    {
        if (!_solutions.ResolveSolution(ent.Owner, ent.Comp.BloodSolutionName, ref ent.Comp.BloodSolution, out var blood)
            || blood.Volume <= FixedPoint2.Zero)
        {
            return null;
        }

        return blood.Clone();
    }

    /// <summary>
    ///     Уборка: клик тряпкой или шваброй (у обеих <see cref="AbsorbentComponent"/>) по следу стирает
    ///     весь след и соседние в радиусе 0.75 тайла — как следы ног. Нужна вода.
    /// </summary>
    private void OnSplatterInteract(Entity<BloodSplatterComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (!TryComp<AbsorbentComponent>(args.Used, out var absorbent))
            return;

        var useDelay = CompOrNull<UseDelayComponent>(args.Used);
        if (useDelay != null && _useDelay.IsDelayed((args.Used, useDelay)))
            return;

        if (!_solutions.TryGetSolution(args.Used, absorbent.SolutionName, out var absorber) || absorber is null)
            return;

        var absorberSolution = absorber.Value.Comp.Solution;
        var water = absorberSolution.GetTotalPrototypeQuantity(WaterReagent);
        if (water <= FixedPoint2.Zero)
        {
            _popups.PopupEntity(
                Loc.GetString("mopping-system-no-water", ("used", args.Used)),
                args.Used,
                args.User);
            return;
        }

        _stainBuffer.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, WipeRadius, _stainBuffer, LookupFlags.Uncontained);

        if (_stainBuffer.Count == 0)
            _stainBuffer.Add(ent);

        var wiped = false;

        foreach (var stain in _stainBuffer)
        {
            if (!Exists(stain))
                continue;

            var take = FixedPoint2.Min(water, FixedPoint2.New(WipeWaterPerStain));
            if (take <= FixedPoint2.Zero)
                break;

            absorberSolution.SplitSolutionWithOnly(take, WaterReagent);
            water -= take;

            if (stain.Comp.Reagents is { } reagents && reagents.Volume > FixedPoint2.Zero)
            {
                var blood = reagents.SplitSolution(FixedPoint2.Min(reagents.Volume, FixedPoint2.New(1)));
                absorberSolution.AddSolution(blood, _proto);
            }

            if (stain.Comp.Dna is { } dna)
                EnsureComp<ForensicsComponent>(args.Used).DNAs.Add(dna);

            SpawnAttachedTo(absorbent.MoppedEffect.Id, Transform(stain).Coordinates);
            QueueDel(stain);
            wiped = true;
        }

        if (!wiped)
            return;

        _solutions.UpdateChemicals(absorber.Value);
        _audio.PlayPvs(absorbent.PickupSound, args.Used);

        if (useDelay != null)
            _useDelay.TryResetDelay((args.Used, useDelay));

        args.Handled = true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _ttlTimer += frameTime;
        if (_ttlTimer < 1f)
            return;

        _ttlTimer = 0f;
        var now = _timing.CurTime;

        var query = EntityQueryEnumerator<BloodSplatterComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (now - comp.SpawnedAt >= StainLifetime)
                QueueDel(uid);
        }

        if (_lastRoll.Count == 0)
            return;

        List<EntityUid>? stale = null;
        foreach (var (uid, time) in _lastRoll)
        {
            if (now - time < RollMemory)
                continue;

            (stale ??= new List<EntityUid>()).Add(uid);
        }

        if (stale is null)
            return;

        foreach (var uid in stale)
            _lastRoll.Remove(uid);
    }

    private static FixedPoint2 GetPhysicalDamage(DamageSpecifier damage)
    {
        var total = FixedPoint2.Zero;

        foreach (var (type, value) in damage.DamageDict)
        {
            if (value <= FixedPoint2.Zero)
                continue;

            if (type.Id is "Blunt" or "Slash" or "Piercing")
                total += value;
        }

        return total;
    }
}
