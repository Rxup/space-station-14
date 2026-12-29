using Content.Shared.Backmen.Projectiles.ImpactMarks;
using Robust.Client.Graphics;

namespace Content.Client.Backmen.Projectiles.ImpactMarks;

public sealed partial class ImpactParticleSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlay = default!;

    private ImpactParticleOverlay? _impactOverlay;

    public override void Initialize()
    {
        base.Initialize();

        _impactOverlay = new ImpactParticleOverlay();
        _overlay.AddOverlay(_impactOverlay);
        SubscribeAllEvent<ImpactDebrisEvent>(OnImpactDebris);
    }

    public override void Shutdown()
    {
        if (_impactOverlay != null)
        {
            _overlay.RemoveOverlay(_impactOverlay);
            _impactOverlay.Dispose();
            _impactOverlay = null;
        }

        base.Shutdown();
    }

    private void OnImpactDebris(ImpactDebrisEvent ev)
    {
        _impactOverlay?.AddImpact(
            ev.Coordinates,
            ev.Direction,
            ev.Normal,
            ev.Debris,
            ev.Smoke,
            ev.SpawnDebris);
    }
}
