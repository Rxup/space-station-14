using System.Numerics;
using Content.Client.Stealth;
using Content.Shared.Backmen.CCVar;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Components;
using Content.Shared.Stealth.Components;
using Robust.Client.ComponentTrees;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.Backmen.ReBELL.Lighting;

/// <summary>
///     ReBELL 2: динамические тени от мобов. Как в шейдерах Minecraft — на каждый источник света
///     своя тень, поэтому при нескольких лампах тени не крутятся, а просто расходятся в разные стороны.
///     Направление и длина каждой тени зависят от своего источника.
/// </summary>
public sealed partial class MobShadowOverlay : Overlay
{
    [Dependency] private IEntityManager _ent = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    private StealthSystem? _stealth;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    private readonly LightTreeSystem _lightTree;
    private readonly SharedTransformSystem _xform;
    private readonly SpriteSystem _sprite;
    private readonly EntityQuery<SpriteComponent> _spriteQuery;
    private readonly EntityQuery<MobStateComponent> _mobQuery;
    private readonly EntityQuery<GhostComponent> _ghostQuery;
    private readonly EntityQuery<StealthComponent> _stealthQuery;
    private readonly Texture _shadow;

    private readonly List<Entity<SharedPointLightComponent, TransformComponent>> _lights = new();
    private readonly List<EntityUid> _mobs = new();
    private readonly Dictionary<EntityUid, ShadowState> _states = new();
    private readonly Dictionary<EntityUid, SmoothedEnergy> _energies = new();
    private readonly List<LightCandidate> _candidates = new();
    private readonly List<LightCandidate> _selected = new();
    private readonly List<EntityUid> _stale = new();

    private const float MaxLightDistance = 10f;
    private const float WeightCutoff = 0.25f;
    private const float WeightPower = 3.5f;
    private const float StateLifetime = 2f;
    private const float TeleportSnapDistance = 3f;
    private const float EnergyLerpSpeed = 6f;
    private const float MinAngleBetweenShadows = 0.5f; // ~28 градусов
    private const float AlphaLerpSpeed = 8f;

    private float _frameTime = 1f / 60f;

    private float MobShadowStrength { get; set; } = 0.55f;
    private bool MobShadowsEnabled { get; set; } = true;
    private float MobShadowTurnSpeed { get; set; } = 3.5f;
    private int MobShadowSources { get; set; } = 2;

    private readonly struct LightCandidate
    {
        public readonly EntityUid Light;
        public readonly Vector2 Position;
        public readonly float Weight;
        public readonly Angle Direction;

        public LightCandidate(EntityUid light, Vector2 position, float weight, Angle direction)
        {
            Light = light;
            Position = position;
            Weight = weight;
            Direction = direction;
        }
    }

    private sealed class ShadowSlot
    {
        public EntityUid Light;
        public Angle Direction;
        public Angle TargetDirection;
        public float Alpha;
        public float TargetAlpha;
        public bool Assigned;
    }

    private sealed class ShadowState
    {
        public readonly List<ShadowSlot> Slots = new();
        public Vector2 LastPosition;
        public bool Initialized;
        public float LastSeen;
    }

    private sealed class SmoothedEnergy
    {
        public float Value;
        public float LastSeen;
    }

    public MobShadowOverlay()
    {
        IoCManager.InjectDependencies(this);
        _lightTree = _ent.System<LightTreeSystem>();
        _xform = _ent.System<SharedTransformSystem>();
        _sprite = _ent.System<SpriteSystem>();
        _spriteQuery = _ent.GetEntityQuery<SpriteComponent>();
        _mobQuery = _ent.GetEntityQuery<MobStateComponent>();
        _ghostQuery = _ent.GetEntityQuery<GhostComponent>();
        _stealthQuery = _ent.GetEntityQuery<StealthComponent>();
        _ent.TrySystem(out _stealth);

        var rsi = _cache.GetResource<RSIResource>("/Textures/_Backmen/ReBELL/Lighting/shadow.rsi").RSI;
        _shadow = rsi["shadow"].GetFrames(RsiDirection.South)[0];

        ZIndex = 10;

        _cfg.OnValueChanged(CCVars.ReBELLMobShadowsEnabled, OnMobShadowsEnabledChanged, true);
        _cfg.OnValueChanged(CCVars.ReBELLMobShadows, OnMobShadowStrengthChanged, true);
        _cfg.OnValueChanged(CCVars.ReBELLMobShadowTurnSpeed, OnMobShadowTurnSpeedChanged, true);
        _cfg.OnValueChanged(CCVars.ReBELLMobShadowSources, OnMobShadowSourcesChanged, true);
    }

    private void OnMobShadowsEnabledChanged(bool value) => MobShadowsEnabled = value;
    private void OnMobShadowStrengthChanged(float value) => MobShadowStrength = Math.Clamp(value, 0f, 1f);
    private void OnMobShadowTurnSpeedChanged(float value) => MobShadowTurnSpeed = MathF.Max(0.01f, value);
    private void OnMobShadowSourcesChanged(int value) => MobShadowSources = Math.Clamp(value, 1, 4);

    protected override void DisposeBehavior()
    {
        _cfg.UnsubValueChanged(CCVars.ReBELLMobShadowsEnabled, OnMobShadowsEnabledChanged);
        _cfg.UnsubValueChanged(CCVars.ReBELLMobShadows, OnMobShadowStrengthChanged);
        _cfg.UnsubValueChanged(CCVars.ReBELLMobShadowTurnSpeed, OnMobShadowTurnSpeedChanged);
        _cfg.UnsubValueChanged(CCVars.ReBELLMobShadowSources, OnMobShadowSourcesChanged);

        base.DisposeBehavior();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _frameTime = Math.Clamp(args.DeltaSeconds, 0.001f, 0.1f);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var strength = MobShadowStrength;
        if (!MobShadowsEnabled || strength <= 0.01f || args.MapId == MapId.Nullspace)
            return;

        var turnSpeed = MobShadowTurnSpeed;
        var maxSources = MobShadowSources;

        if (_stealth == null)
            _ent.TrySystem(out _stealth);

        _lights.Clear();
        _lightTree.QueryAabb(_lights, args.MapId, args.WorldAABB, true);
        if (_lights.Count == 0)
            return;

        _mobs.Clear();
        var query = _ent.EntityQueryEnumerator<SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var sprite, out var xform))
        {
            if (!sprite.Visible || sprite.ContainerOccluded || xform.GridUid == null)
                continue;

            if (!_mobQuery.HasComponent(uid) || _ghostQuery.HasComponent(uid))
                continue;

            // Невидимые (Stealth) мобы не должны выдавать себя тенью.
            if (_stealth != null
                && _stealthQuery.TryGetComponent(uid, out var stealth)
                && _stealth.GetVisibility(uid, stealth) < 0.05f)
                continue;

            var bounds = _sprite.GetLocalBounds((uid, sprite));
            if (bounds.Width <= 0.02f || bounds.Height <= 0.02f)
                continue;

            _mobs.Add(uid);
        }

        var now = (float) _timing.CurTime.TotalSeconds;

        // Мерцание ламп не должно дёргать веса теней.
        SmoothLightEnergy(now);

        var handle = args.WorldHandle;
        handle.UseShader(null);

        foreach (var uid in _mobs)
        {
            if (!_spriteQuery.TryGetComponent(uid, out var sprite))
                continue;

            var xform = _ent.GetComponent<TransformComponent>(uid);
            var mobPos = _xform.GetWorldPosition(xform);
            var spriteBounds = _sprite.GetLocalBounds((uid, sprite));

            var state = GetState(uid);
            state.LastSeen = now;
            EnsureSlots(state, maxSources);

            SelectSources(mobPos, now, maxSources);

            var maxWeight = _candidates.Count > 0 ? _candidates[0].Weight : 0f;
            var baseAlpha = Math.Clamp(0.4f + maxWeight * 0.5f, 0f, 0.8f) * strength;

            ApplySlots(state, mobPos, turnSpeed, baseAlpha);

            DrawShadowForMob(handle, mobPos, spriteBounds, state);
        }

        Cleanup(now);
        handle.UseShader(null);
    }

    /// <summary>
    ///     Собирает до <see cref="maxSources"/> независимых источников света для моба:
    ///     ближайшие по весу, но с разными направлениями, чтобы тени не накладывались друг на друга.
    /// </summary>
    private void SelectSources(Vector2 mobPos, float now, int maxSources)
    {
        _candidates.Clear();

        foreach (var lightEnt in _lights)
        {
            var light = lightEnt.Comp1;
            if (!light.Enabled || light.Energy <= 0.01f)
                continue;

            var lightPos = _xform.GetWorldPosition(lightEnt.Comp2) +
                           _xform.GetWorldRotation(lightEnt.Comp2).RotateVec(light.Offset);

            var delta = mobPos - lightPos;
            var distance = delta.Length();
            var radius = MathF.Min(light.Radius, MaxLightDistance);

            if (distance <= 0.02f || distance > radius)
                continue;

            var falloff = MathF.Max(0f, 1f - distance / radius);
            var energy = GetSmoothedEnergy(lightEnt.Owner, light.Energy, now);
            var weight = MathF.Pow(falloff, WeightPower) * Math.Clamp(energy, 0.05f, 2f);

            if (weight <= 0.0001f)
                continue;

            _candidates.Add(new LightCandidate(lightEnt.Owner, lightPos, weight, new Angle(delta)));
        }

        if (_candidates.Count == 0)
        {
            _selected.Clear();
            return;
        }

        _candidates.Sort(static (a, b) => b.Weight.CompareTo(a.Weight));

        var cutoff = _candidates[0].Weight * WeightCutoff;

        _selected.Clear();
        foreach (var candidate in _candidates)
        {
            if (candidate.Weight < cutoff)
                break;

            if (_selected.Count >= maxSources)
                break;

            var overlaps = false;
            foreach (var chosen in _selected)
            {
                if (Math.Abs(Angle.ShortestDistance(chosen.Direction, candidate.Direction).Theta) < MinAngleBetweenShadows)
                {
                    overlaps = true;
                    break;
                }
            }

            if (overlaps)
                continue;

            _selected.Add(candidate);
        }
    }

    private void ApplySlots(
        ShadowState state,
        Vector2 mobPos,
        float turnSpeed,
        float baseAlpha)
    {
        var teleported = state.Initialized &&
                         (mobPos - state.LastPosition).LengthSquared() > TeleportSnapDistance * TeleportSnapDistance;

        // Сбрасываем сопоставление и цели.
        foreach (var slot in state.Slots)
        {
            slot.Assigned = false;
            slot.TargetAlpha = 0f;
        }

        var maxWeight = _candidates.Count > 0 ? MathF.Max(_candidates[0].Weight, 0.0001f) : 0.0001f;

        // 1. Сначала закрепляем уже существующие источники за их слотами,
        // чтобы новый источник не мог забрать слот остающегося.
        foreach (var candidate in _selected)
        {
            var slot = FindSlotByLight(state, candidate.Light);
            if (slot == null)
                continue;

            var share = _selected.Count > 1 ? candidate.Weight / maxWeight : 1f;
            slot.Assigned = true;
            slot.TargetDirection = candidate.Direction;
            slot.TargetAlpha = baseAlpha * (0.45f + 0.55f * share);
        }

        // 2. Новые источники распределяем только по свободным слотам.
        foreach (var candidate in _selected)
        {
            if (FindSlotByLight(state, candidate.Light) != null)
                continue;

            var slot = FindFreeSlot(state);
            if (slot == null)
                continue;

            var share = _selected.Count > 1 ? candidate.Weight / maxWeight : 1f;
            var targetAlpha = baseAlpha * (0.45f + 0.55f * share);

            slot.Light = candidate.Light;
            slot.Direction = candidate.Direction;
            slot.TargetDirection = candidate.Direction;
            slot.Alpha = teleported ? targetAlpha : 0f;
            slot.TargetAlpha = targetAlpha;
            slot.Assigned = true;
            state.Initialized = true;
        }

        // Сглаживание.
        foreach (var slot in state.Slots)
        {
            if (teleported)
            {
                slot.Direction = slot.TargetDirection;
                slot.Alpha = slot.TargetAlpha;
                continue;
            }

            var delta = (float) Angle.ShortestDistance(slot.Direction, slot.TargetDirection).Theta;
            var maxStep = turnSpeed * _frameTime;
            slot.Direction = new Angle(slot.Direction.Theta + Math.Clamp(delta, -maxStep, maxStep));

            slot.Alpha = MathHelper.Lerp(slot.Alpha, slot.TargetAlpha, Math.Clamp(_frameTime * AlphaLerpSpeed, 0f, 1f));
            if (MathF.Abs(slot.Alpha - slot.TargetAlpha) < 0.005f)
                slot.Alpha = slot.TargetAlpha;
        }

        state.LastPosition = mobPos;
    }

    private static ShadowSlot? FindSlotByLight(ShadowState state, EntityUid light)
    {
        foreach (var slot in state.Slots)
        {
            if (slot.Light == light)
                return slot;
        }

        return null;
    }

    private static ShadowSlot? FindFreeSlot(ShadowState state)
    {
        ShadowSlot? weakest = null;

        foreach (var slot in state.Slots)
        {
            if (slot.Assigned)
                continue;

            if (slot.Alpha <= 0.01f)
                return slot;

            if (weakest == null || slot.Alpha < weakest.Alpha)
                weakest = slot;
        }

        return weakest;
    }

    private void DrawShadowForMob(DrawingHandleWorld handle, Vector2 mobPos, Box2 spriteBounds, ShadowState state)
    {
        var baseSize = MathF.Max(spriteBounds.Width, spriteBounds.Height);

        foreach (var slot in state.Slots)
        {
            if (slot.Alpha <= 0.01f)
                continue;

            var shadowDir = slot.Direction.ToVec();
            var offset = MathF.Min(0.25f + slot.Alpha * 0.5f, 0.9f);
            var shadowPos = mobPos + shadowDir * offset;

            var length = baseSize * (1.5f + MathF.Min(slot.Alpha, 0.8f) * 1.5f);
            var width = length * 0.6f;

            // Мягкая полутень (пенумбра) — шире и слабее основной тени.
            DrawShadow(handle, shadowPos, slot.Direction, length * 1.3f, width * 1.3f,
                new Color(0f, 0f, 0f, slot.Alpha * 0.4f));

            // Основная тень.
            DrawShadow(handle, shadowPos, slot.Direction, length, width, new Color(0f, 0f, 0f, slot.Alpha));
        }
    }

    private void DrawShadow(DrawingHandleWorld handle, Vector2 pos, Angle angle, float length, float width, Color color)
    {
        var half = new Vector2(length * 0.5f, width * 0.5f);
        var quad = new Box2Rotated(new Box2(pos - half, pos + half), angle, pos);
        handle.DrawTextureRect(_shadow, quad, color);
    }

    private static void EnsureSlots(ShadowState state, int count)
    {
        while (state.Slots.Count < count)
            state.Slots.Add(new ShadowSlot());

        if (state.Slots.Count > count)
            state.Slots.RemoveRange(count, state.Slots.Count - count);
    }

    private void SmoothLightEnergy(float now)
    {
        var lerp = Math.Clamp(_frameTime * EnergyLerpSpeed, 0f, 1f);

        foreach (var lightEnt in _lights)
        {
            if (!_energies.TryGetValue(lightEnt.Owner, out var energy))
            {
                energy = new SmoothedEnergy { Value = lightEnt.Comp1.Energy };
                _energies[lightEnt.Owner] = energy;
            }
            else
            {
                energy.Value = MathHelper.Lerp(energy.Value, lightEnt.Comp1.Energy, lerp);
            }

            energy.LastSeen = now;
        }
    }

    private float GetSmoothedEnergy(EntityUid uid, float raw, float now)
    {
        if (!_energies.TryGetValue(uid, out var energy))
        {
            energy = new SmoothedEnergy { Value = raw };
            _energies[uid] = energy;
        }

        energy.LastSeen = now;
        return energy.Value;
    }

    private ShadowState GetState(EntityUid uid)
    {
        if (!_states.TryGetValue(uid, out var state))
        {
            state = new ShadowState();
            _states[uid] = state;
        }

        return state;
    }

    private void Cleanup(float now)
    {
        if (_states.Count == 0 && _energies.Count == 0)
            return;

        _stale.Clear();

        foreach (var (uid, state) in _states)
        {
            if (now - state.LastSeen > StateLifetime)
                _stale.Add(uid);
        }

        foreach (var uid in _stale)
            _states.Remove(uid);

        _stale.Clear();

        foreach (var (uid, energy) in _energies)
        {
            if (now - energy.LastSeen > StateLifetime)
                _stale.Add(uid);
        }

        foreach (var uid in _stale)
            _energies.Remove(uid);
    }
}
