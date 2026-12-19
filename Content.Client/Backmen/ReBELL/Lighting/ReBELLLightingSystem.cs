using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Client.Backmen.ReBELL.Lighting;

/// <summary>
///     ReBELL 2: регистрирует оверлеи освещения (ореолы/лучи, тени и цветокоррекцию).
/// </summary>
public sealed partial class ReBELLLightingSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlay = default!;

    private LightGlowOverlay? _glow;
    private ReBELLGradeOverlay? _grade;
    private MobShadowOverlay? _shadows;

    public override void Initialize()
    {
        base.Initialize();

        _glow = new LightGlowOverlay();
        _overlay.AddOverlay(_glow);

        _grade = new ReBELLGradeOverlay();
        _overlay.AddOverlay(_grade);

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

        if (_grade != null)
        {
            _overlay.RemoveOverlay(_grade);
            _grade.Dispose();
            _grade = null;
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
