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

    public ReBELLGradeOverlay()
    {
        IoCManager.InjectDependencies(this);
        _shader = _proto.Index(ShaderId).InstanceUnique();
        ZIndex = 21;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        var exposure = Math.Clamp(_cfg.GetCVar(CCVars.ReBELLExposure), 0.05f, 2f);
        var crush = Math.Clamp(_cfg.GetCVar(CCVars.ReBELLShadowCrush), 0f, 1f);

        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("Exposure", exposure);
        _shader.SetParameter("ShadowCrush", crush);

        var handle = args.WorldHandle;
        handle.UseShader(_shader);
        handle.DrawRect(args.WorldBounds, Color.White);
        handle.UseShader(null);
    }
}
