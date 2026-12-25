using Content.Shared.Backmen.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;

namespace Content.Client.Backmen.ReBELL.Lighting;

/// <summary>
///     ReBELL 2: общее затемнение без виньетки.
///     Приглушает экспозицию и глубже проваливает тени, чтобы станция выглядела мрачнее.
/// </summary>
public sealed partial class ReBELLGradeOverlay : Overlay
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    public override bool RequestScreenTexture => true;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    private static readonly ProtoId<ShaderPrototype> ShaderId = "ReBELLGrade";

    private readonly ShaderInstance _shader;

    private float Exposure { get; set; } = 0.92f;
    private float ShadowCrush { get; set; } = 0.65f;

    public ReBELLGradeOverlay()
    {
        IoCManager.InjectDependencies(this);
        _shader = _proto.Index(ShaderId).InstanceUnique();
        ZIndex = 21;

        _cfg.OnValueChanged(CCVars.ReBELLExposure, OnExposureChanged, true);
        _cfg.OnValueChanged(CCVars.ReBELLShadowCrush, OnShadowCrushChanged, true);
    }

    private void OnExposureChanged(float value) => Exposure = Math.Clamp(value, 0.05f, 2f);
    private void OnShadowCrushChanged(float value) => ShadowCrush = Math.Clamp(value, 0f, 1f);

    protected override void DisposeBehavior()
    {
        _cfg.UnsubValueChanged(CCVars.ReBELLExposure, OnExposureChanged);
        _cfg.UnsubValueChanged(CCVars.ReBELLShadowCrush, OnShadowCrushChanged);

        base.DisposeBehavior();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("Exposure", Exposure);
        _shader.SetParameter("ShadowCrush", ShadowCrush);

        var handle = args.WorldHandle;
        handle.UseShader(_shader);
        handle.DrawRect(args.WorldBounds, Color.White);
        handle.UseShader(null);
    }
}
