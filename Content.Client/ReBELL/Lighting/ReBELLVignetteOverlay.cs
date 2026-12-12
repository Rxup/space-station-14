using Content.Shared.Backmen.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.ReBELL.Lighting;

/// <summary>
///     ReBELL 2: общее затемнение и «жуткая» цветокоррекция.
///     Приглушает экспозицию, уводит кадр в холод, проваливает тени, добавляет виньетку и лёгкое зерно.
///     Рисуется поверх мира, но под интерфейсом.
/// </summary>
public sealed class ReBELLVignetteOverlay : Overlay
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override bool RequestScreenTexture => true;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    private static readonly ProtoId<ShaderPrototype> ShaderId = "ReBELLVignette";

    private readonly ShaderInstance _shader;

    public ReBELLVignetteOverlay()
    {
        IoCManager.InjectDependencies(this);
        _shader = _proto.Index(ShaderId).InstanceUnique();
        ZIndex = 21;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var strength = Math.Clamp(_cfg.GetCVar(CCVars.ReBELLVignette), 0f, 1f);
        if (strength <= 0f || ScreenTexture == null)
            return;

        var exposure = Math.Clamp(_cfg.GetCVar(CCVars.ReBELLExposure), 0.05f, 2f);
        var grain = Math.Clamp(_cfg.GetCVar(CCVars.ReBELLGrain), 0f, 0.5f);

        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("Exposure", exposure);
        _shader.SetParameter("Vignette", 0.65f * strength);
        _shader.SetParameter("Darkness", 0.10f * strength);
        _shader.SetParameter("Desaturation", 0.30f * strength);
        _shader.SetParameter("ShadowCrush", Math.Clamp(_cfg.GetCVar(CCVars.ReBELLShadowCrush), 0f, 1f));
        _shader.SetParameter("Tint", new Color(0.05f, 0.08f, 0.12f, 0.22f * strength));
        _shader.SetParameter("Grain", grain);
        _shader.SetParameter("Time", (float) _timing.CurTime.TotalSeconds);

        var handle = args.WorldHandle;
        handle.UseShader(_shader);
        handle.DrawRect(args.WorldBounds, Color.White);
        handle.UseShader(null);
    }
}
