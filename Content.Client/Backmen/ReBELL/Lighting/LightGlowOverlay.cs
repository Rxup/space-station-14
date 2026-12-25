using System.Numerics;
using Content.Shared.Backmen.CCVar;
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
///     ReBELL 2: мягкие ореолы и лучи вокруг источников света.
///     Свет рисуется аддитивно-подобной текстурой поверх сцены, поэтому картинка становится
///     «дороже», но сама сцена не светлеет — мрачность станции сохраняется.
/// </summary>
public sealed partial class LightGlowOverlay : Overlay
{
    [Dependency] private IEntityManager _ent = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    private readonly LightTreeSystem _lightTree;
    private readonly SharedTransformSystem _xform;
    private readonly Texture _glow;
    private readonly Texture _core;
    private readonly Texture _rays;
    private readonly List<Entity<SharedPointLightComponent, TransformComponent>> _lights = new();

    private int GlowQuality { get; set; } = 2;
    private float GlowStrength { get; set; } = 0.65f;

    public LightGlowOverlay()
    {
        IoCManager.InjectDependencies(this);
        _lightTree = _ent.System<LightTreeSystem>();
        _xform = _ent.System<SharedTransformSystem>();

        var rsi = _cache.GetResource<RSIResource>("/Textures/_Backmen/ReBELL/Lighting/glow.rsi").RSI;
        _glow = rsi["glow"].GetFrames(RsiDirection.South)[0];
        _core = rsi["core"].GetFrames(RsiDirection.South)[0];
        _rays = rsi["rays"].GetFrames(RsiDirection.South)[0];

        ZIndex = 20;

        _cfg.OnValueChanged(CCVars.ReBELLLightGlow, OnGlowQualityChanged, true);
        _cfg.OnValueChanged(CCVars.ReBELLLightGlowStrength, OnGlowStrengthChanged, true);
    }

    private void OnGlowQualityChanged(int value) => GlowQuality = value;
    private void OnGlowStrengthChanged(float value) => GlowStrength = Math.Clamp(value, 0f, 3f);

    protected override void DisposeBehavior()
    {
        _cfg.UnsubValueChanged(CCVars.ReBELLLightGlow, OnGlowQualityChanged);
        _cfg.UnsubValueChanged(CCVars.ReBELLLightGlowStrength, OnGlowStrengthChanged);

        base.DisposeBehavior();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var quality = GlowQuality;
        if (quality <= 0 || args.MapId == MapId.Nullspace)
            return;

        var strength = GlowStrength;
        if (strength <= 0f)
            return;

        _lights.Clear();
        _lightTree.QueryAabb(_lights, args.MapId, args.WorldAABB, true);
        if (_lights.Count == 0)
            return;

        var handle = args.WorldHandle;
        handle.UseShader(null);

        foreach (var lightEnt in _lights)
        {
            var light = lightEnt.Comp1;
            var xform = lightEnt.Comp2;

            if (!light.Enabled || light.Energy <= 0.01f)
                continue;

            var radius = light.Radius;
            if (radius <= 0.05f)
                continue;

            var worldPos = _xform.GetWorldPosition(xform);
            var worldRot = _xform.GetWorldRotation(xform);
            var pos = worldPos + worldRot.RotateVec(light.Offset);

            var energy = Math.Clamp(light.Energy, 0.05f, 3f);
            var color = light.Color;
            var phase = MathF.Abs(pos.X * 12.9898f + pos.Y * 78.233f) % MathF.Tau;

            // Ограничиваем визуальный радиус: у ламп он может быть в 10+ тайлов,
            // иначе ореолы заливают весь экран белой дымкой.
            var glowRadius = MathF.Min(radius, 4.5f);

            // Мягкий ореол вокруг лампы.
            var haloAlpha = Math.Clamp(0.007f + 0.026f * MathF.Sqrt(energy), 0f, 0.045f) * strength;
            DrawQuad(handle, _glow, pos, Angle.Zero, glowRadius * 1.55f, color.WithAlpha(haloAlpha));

            // Горячее ядро.
            var coreAlpha = Math.Clamp(0.025f + 0.08f * energy, 0f, 0.15f) * strength;
            DrawQuad(handle, _core, pos, Angle.Zero, glowRadius * 0.5f, color.WithAlpha(coreAlpha));

            if (quality < 2)
                continue;

            // Лучи: статичные, маленькие и почти прозрачные — только намёк на блик.
            var rayAlpha = Math.Clamp(0.003f + 0.008f * MathF.Sqrt(energy), 0f, 0.02f) * strength;
            DrawQuad(handle, _rays, pos, new Angle(phase), MathF.Min(glowRadius * 0.95f, 2.8f), color.WithAlpha(rayAlpha));
        }

        handle.UseShader(null);
    }

    private static void DrawQuad(DrawingHandleWorld handle, Texture texture, Vector2 pos, Angle rot, float size, Color color)
    {
        var half = new Vector2(size * 0.5f, size * 0.5f);
        var quad = new Box2Rotated(new Box2(pos - half, pos + half), rot, pos);
        handle.DrawTextureRect(texture, quad, color);
    }
}
