using System;
using System.Collections.Generic;
using Content.Shared.Backmen.Body.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Client.Backmen.Medical;

/// <summary>
/// Produces client-only hallucinations for the local player while their brain organ is damaged.
/// Nothing here is networked: other players cannot see the silhouettes or hear the screams.
/// </summary>
public sealed partial class BrainDamageEffectsSystem : EntitySystem
{
    private static readonly EntProtoId SilhouettePrototype = "BrainDamageSilhouette";

    private static readonly SoundCollectionSpecifier[] ScreamCollections =
    {
        new("MaleScreams") { Params = AudioParams.Default.WithVolume(-5f).WithMaxDistance(14f) },
        new("FemaleScreams") { Params = AudioParams.Default.WithVolume(-5f).WithMaxDistance(14f) },
        new("AgonyScreamsMale") { Params = AudioParams.Default.WithVolume(-5f).WithMaxDistance(14f) },
        new("AgonyScreamsFemale") { Params = AudioParams.Default.WithVolume(-5f).WithMaxDistance(14f) },
        new("PainShockScreamsMale") { Params = AudioParams.Default.WithVolume(-5f).WithMaxDistance(14f) },
        new("PainShockScreamsFemale") { Params = AudioParams.Default.WithVolume(-5f).WithMaxDistance(14f) },
    };

    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private BkmBodySharedSystem _body = default!;

    private readonly List<SilhouetteState> _silhouettes = new();
    private BrainDamageVhsOverlay _overlay = default!;
    private EntityUid? _lastPlayer;
    private TimeSpan _nextScream;
    private TimeSpan _nextSilhouette;
    private bool _active;

    public override void Initialize()
    {
        base.Initialize();

        _overlay = new BrainDamageVhsOverlay();
        _overlayManager.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        _overlayManager.RemoveOverlay(_overlay);
        ClearSilhouettes();
        base.Shutdown();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_timing.IsFirstTimePredicted)
            return;

        var now = _timing.CurTime;
        UpdateSilhouettes(now);

        var localPlayer = _playerManager.LocalEntity;
        if (localPlayer != _lastPlayer)
            ResetEffects(localPlayer);

        if (localPlayer is not { } player || !_body.TryGetBrainDamageSeverity(player, out var severity))
        {
            if (_active)
            {
                _active = false;
                _overlay.Intensity = 0f;
                ClearSilhouettes();
            }

            return;
        }

        if (!_active)
        {
            _active = true;
            _nextScream = now + TimeSpan.FromSeconds(_random.NextFloat(1f, 2.5f));
            _nextSilhouette = now + TimeSpan.FromSeconds(_random.NextFloat(1.5f, 3.5f));
        }

        _overlay.Intensity = Math.Clamp(0.18f + severity * 0.7f, 0f, 0.9f);

        if (now >= _nextScream)
        {
            PlayScream(player);
            _nextScream = now + TimeSpan.FromSeconds(_random.NextFloat(
                MathHelper.Lerp(18f, 4f, severity),
                MathHelper.Lerp(36f, 11f, severity)));
        }

        if (now >= _nextSilhouette)
        {
            SpawnSilhouettes(player, severity);
            _nextSilhouette = now + TimeSpan.FromSeconds(_random.NextFloat(
                MathHelper.Lerp(16f, 5f, severity),
                MathHelper.Lerp(32f, 11f, severity)));
        }
    }

    private void ResetEffects(EntityUid? localPlayer)
    {
        _lastPlayer = localPlayer;
        _active = false;
        _overlay.Intensity = 0f;
        ClearSilhouettes();
    }

    private void PlayScream(EntityUid player)
    {
        var sound = _random.Pick(ScreamCollections);
        var coords = Transform(player).Coordinates.Offset(_random.NextVector2(2f, 6f));
        _audio.PlayStatic(sound, player, coords);
    }

    private void SpawnSilhouettes(EntityUid player, float severity)
    {
        // Dark figures are local entities: the server never sees them and nobody else can.
        var count = severity > 0.55f ? 2 : 1;

        for (var i = 0; i < count; i++)
        {
            var coords = Transform(player).Coordinates.Offset(_random.NextVector2(2.5f, 5.5f));
            var silhouette = Spawn(SilhouettePrototype, coords);

            if (!TryComp<SpriteComponent>(silhouette, out var sprite))
            {
                QueueDel(silhouette);
                continue;
            }

            sprite.Color = new Color(0.015f, 0.015f, 0.025f, 0f);
            var now = _timing.CurTime;
            _silhouettes.Add(new SilhouetteState(
                silhouette, now, now + TimeSpan.FromSeconds(_random.NextFloat(2.5f, 4.5f))));
        }
    }

    private void UpdateSilhouettes(TimeSpan now)
    {
        for (var i = _silhouettes.Count - 1; i >= 0; i--)
        {
            var silhouette = _silhouettes[i];

            if (now >= silhouette.End || !Exists(silhouette.Entity))
            {
                if (Exists(silhouette.Entity))
                    QueueDel(silhouette.Entity);

                _silhouettes.RemoveAt(i);
                continue;
            }

            if (!TryComp<SpriteComponent>(silhouette.Entity, out var sprite))
                continue;

            var elapsed = (float)(now - silhouette.Start).TotalSeconds;
            var remaining = (float)(silhouette.End - now).TotalSeconds;
            var alpha = Math.Clamp(MathF.Min(elapsed / 0.25f, remaining / 0.75f), 0f, 1f);
            sprite.Color = new Color(0.015f, 0.015f, 0.025f, alpha * 0.85f);
        }
    }

    private void ClearSilhouettes()
    {
        foreach (var silhouette in _silhouettes)
        {
            if (Exists(silhouette.Entity))
                QueueDel(silhouette.Entity);
        }

        _silhouettes.Clear();
    }

    private readonly record struct SilhouetteState(EntityUid Entity, TimeSpan Start, TimeSpan End);
}
