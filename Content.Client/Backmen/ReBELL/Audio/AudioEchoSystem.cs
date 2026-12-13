using System;
using Content.Shared.Backmen.CCVar;
using Content.Shared.Tag;
using Robust.Client.Audio;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Effects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.Backmen.ReBELL.Audio;

/// <summary>
///     ReBELL 2: эхо/реверберация для всего аудио мира.
///     Один auxiliary-слот, в который посылаются все AudioComponent; эффект переключается
///     между «сухо» (космос/открытые зоны) и EAX-пресетом (помещение) по окружению слушателя.
/// </summary>
public sealed partial class AudioEchoSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private IGameTiming _timing = default!;

    private AudioSystem _audio = default!;

    private EntityUid? _auxUid;
    private AudioAuxiliaryComponent? _aux;
    private EntityUid? _effectUid;
    private AudioEffectComponent? _effect;

    private readonly HashSet<EntityUid> _echoed = new();
    private readonly List<EntityUid> _stale = new();

    private bool _available;
    private bool _initPending = true;
    private int _initAttempts;
    private TimeSpan _nextInitAttempt;
    private bool _wet;
    private string _lastPreset = string.Empty;
    private float _lastGain = -1f;

    private MapId _lastMap = MapId.Nullspace;
    private EntityUid? _lastGrid;
    private Vector2i _lastTile = new(int.MinValue, int.MinValue);
    private TimeSpan _nextEnvironmentCheck;
    private TimeSpan _nextSweep;

    private static readonly TimeSpan EnvironmentFailsafe = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(1);
    private const int WallScanRadius = 2;
    private static readonly ProtoId<TagPrototype> WallTag = "Wall";

    public override void Initialize()
    {
        base.Initialize();

        _audio = EntityManager.System<AudioSystem>();
        EntityManager.EntityInitialized += OnEntityInitialized;
    }

    /// <summary>
    ///     Создание auxiliary/effect нельзя делать в Initialize: EntityManager ещё не готов спавнить сущности.
    ///     Поэтому создаём лениво в Update, с повторами, если что-то пошло не так.
    /// </summary>
    private void TryInitializeEcho()
    {
        if (!_initPending)
            return;

        var now = _timing.CurTime;
        if (now < _nextInitAttempt)
            return;

        _nextInitAttempt = now + TimeSpan.FromSeconds(1);

        try
        {
            var (auxUid, aux) = _audio.CreateAuxiliary();
            var (effectUid, effect) = _audio.CreateEffect();

            _auxUid = auxUid;
            _aux = aux;
            _effectUid = effectUid;
            _effect = effect;
            _available = true;
            _initPending = false;

            RegisterExistingAudio();
            Logger.GetSawmill("rebell.echo").Debug("initialized");
        }
        catch (Exception e)
        {
            _initAttempts++;
            if (_initAttempts >= 5)
            {
                _initPending = false;
                Logger.GetSawmill("rebell.echo").Warning($"audio echo disabled: {e}");
            }
        }
    }

    private void RegisterExistingAudio()
    {
        var query = EntityQueryEnumerator<AudioComponent>();
        while (query.MoveNext(out var uid, out var audio))
        {
            _echoed.Add(uid);
            ApplyAuxiliary(uid, audio);
        }
    }

    private void OnEntityInitialized(Entity<MetaDataComponent> entity)
    {
        if (!_available || !TryComp<AudioComponent>(entity, out var audio))
            return;

        _echoed.Add(entity);
        ApplyAuxiliary(entity, audio);
    }

    private void ApplyAuxiliary(EntityUid uid, AudioComponent audio)
    {
        if (_auxUid == null || audio.Auxiliary == _auxUid)
            return;

        _audio.SetAuxiliary(uid, audio, _auxUid);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        TryInitializeEcho();

        if (!_available || _auxUid == null || _aux == null)
            return;

        var enabled = _cfg.GetCVar(CCVars.ReBELLAudioEcho);

        var now = _timing.CurTime;
        if (enabled && now >= _nextEnvironmentCheck)
        {
            _nextEnvironmentCheck = now + EnvironmentFailsafe;
            UpdateEnvironment();
        }

        if (!enabled && _wet)
        {
            _wet = false;
            SetEffect(null);
        }

        if (enabled && now >= _nextSweep)
        {
            _nextSweep = now + SweepInterval;
            SweepAuxiliary();
        }
    }

    private void UpdateEnvironment()
    {
        if (_player.LocalEntity is not { } local || !TryComp(local, out TransformComponent? xform))
        {
            SetWet(false);
            return;
        }

        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
        {
            SetWet(false);
            return;
        }

        var tile = _map.LocalToTile(gridUid, grid, xform.Coordinates);
        if (xform.MapID == _lastMap && gridUid == _lastGrid && tile == _lastTile && _wet)
            return;

        _lastMap = xform.MapID;
        _lastGrid = gridUid;
        _lastTile = tile;

        var threshold = Math.Clamp(_cfg.GetCVar(CCVars.ReBELLAudioEchoWallThreshold), 0, 25);
        var walls = CountWalls(gridUid, grid, tile);

        SetWet(walls >= threshold);
    }

    private int CountWalls(EntityUid gridUid, MapGridComponent grid, Vector2i center)
    {
        var count = 0;

        for (var dx = -WallScanRadius; dx <= WallScanRadius; dx++)
        {
            for (var dy = -WallScanRadius; dy <= WallScanRadius; dy++)
            {
                var anchored = _map.GetAnchoredEntities(gridUid, grid, center + new Vector2i(dx, dy));
                while (anchored.MoveNext(out var uid))
                {
                    if (_tags.HasTag(uid.Value, WallTag))
                    {
                        count++;
                        break;
                    }
                }
            }
        }

        return count;
    }

    private void SetWet(bool wet)
    {
        if (wet == _wet)
            return;

        _wet = wet;
        Logger.GetSawmill("rebell.echo").Debug($"wet={wet}");

        if (!wet)
        {
            SetEffect(null);
            return;
        }

        EnsurePreset();
        SetEffect(_effectUid);
    }

    private void EnsurePreset()
    {
        if (_effectUid == null || _effect == null)
            return;

        var presetName = _cfg.GetCVar(CCVars.ReBELLAudioEchoPreset);
        var gain = Math.Clamp(_cfg.GetCVar(CCVars.ReBELLAudioEchoGain), 0f, 2f);

        if (presetName == _lastPreset && Math.Abs(gain - _lastGain) < 0.001f)
            return;

        _lastPreset = presetName;
        _lastGain = gain;

        var preset = GetPreset(presetName);
        if (gain != 1f)
            preset.Gain *= gain;

        _audio.SetEffectPreset(_effectUid.Value, _effect, preset);
    }

    private void SetEffect(EntityUid? effectUid)
    {
        if (_auxUid == null || _aux == null)
            return;

        _audio.SetEffect(_auxUid.Value, _aux, effectUid);
    }

    private void SweepAuxiliary()
    {
        if (_echoed.Count == 0)
            return;

        _stale.Clear();

        foreach (var uid in _echoed)
        {
            if (!TryComp<AudioComponent>(uid, out var audio))
            {
                _stale.Add(uid);
                continue;
            }

            ApplyAuxiliary(uid, audio);
        }

        foreach (var uid in _stale)
            _echoed.Remove(uid);

    }

    private static ReverbProperties GetPreset(string name)
    {
        return name.ToLowerInvariant() switch
        {
            "hallway" => ReverbPresets.Hallway,
            "stonecorridor" => ReverbPresets.StoneCorridor,
            "cave" => ReverbPresets.Cave,
            "hangar" => ReverbPresets.Hangar,
            "room" => ReverbPresets.Room,
            "stoneroom" => ReverbPresets.StoneRoom,
            "auditorium" => ReverbPresets.Auditorium,
            "arena" => ReverbPresets.Arena,
            "concerthall" => ReverbPresets.ConcertHall,
            _ => ReverbPresets.StoneCorridor,
        };
    }

    public override void Shutdown()
    {
        EntityManager.EntityInitialized -= OnEntityInitialized;

        if (_auxUid != null)
            QueueDel(_auxUid.Value);

        if (_effectUid != null)
            QueueDel(_effectUid.Value);

        _echoed.Clear();
        _auxUid = null;
        _effectUid = null;
        _aux = null;
        _effect = null;

        base.Shutdown();
    }
}
