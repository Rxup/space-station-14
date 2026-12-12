using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Client.ReBELL.Lighting;

/// <summary>
///     ReBELL 2: регистрирует оверлеи освещения (ореолы/лучи и виньетку).
/// </summary>
public sealed class ReBELLLightingSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlay = default!;

    private LightGlowOverlay? _glow;
    private ReBELLVignetteOverlay? _vignette;
    private MobShadowOverlay? _shadows;

    public override void Initialize()
    {
        base.Initialize();

        _glow = new LightGlowOverlay();
        _overlay.AddOverlay(_glow);

        _vignette = new ReBELLVignetteOverlay();
        _overlay.AddOverlay(_vignette);

        _shadows = new MobShadowOverlay();
        _overlay.AddOverlay(_shadows);
    }

    public override void Shutdown()
    {
        if (_glow != null)
        {
            _overlay.RemoveOverlay(_glow);
            _glow.Dispose();
            _glow = null;
        }

        if (_vignette != null)
        {
            _overlay.RemoveOverlay(_vignette);
            _vignette.Dispose();
            _vignette = null;
        }

        if (_shadows != null)
        {
            _overlay.RemoveOverlay(_shadows);
            _shadows.Dispose();
            _shadows = null;
        }

        base.Shutdown();
    }
}
