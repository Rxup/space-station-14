// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from ArcaneSS14/arcane (Content.Client/_Arcane/Humanoid/HairGradientSystem.cs).

using System.Numerics;
using Content.Client.Stylesheets.Colorspace;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.Humanoid;

public sealed partial class HairGradientSystem : EntitySystem
{
    public static readonly ProtoId<ShaderPrototype> ShaderPrototype = "ArcaneHairGradient";
    public static readonly ProtoId<ShaderPrototype> DisplacedShaderPrototype = "ArcaneHairGradientDisplaced";

    private static readonly Vector4 NoFrame = new(-1f);

    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private readonly Dictionary<EntityUid, Dictionary<string, GradientShader>> _shaders = new();

    private sealed class GradientShader(ProtoId<ShaderPrototype> prototype, ShaderInstance instance)
    {
        public ProtoId<ShaderPrototype> Prototype { get; } = prototype;
        public ShaderInstance Instance { get; } = instance;
    }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SpriteComponent, ComponentShutdown>(OnSpriteShutdown);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        foreach (var layers in _shaders.Values)
        {
            foreach (var shader in layers.Values)
                shader.Instance.Dispose();
        }

        _shaders.Clear();
    }

    private void OnSpriteShutdown(Entity<SpriteComponent> ent, ref ComponentShutdown args)
    {
        if (!_shaders.Remove(ent, out var layers))
            return;

        foreach (var shader in layers.Values)
            shader.Instance.Dispose();
    }

    /// <summary>
    /// Applies (or updates) the gradient shader on a single hair layer.
    /// </summary>
    public void ApplyGradient(
        Entity<SpriteComponent?> sprite,
        string layerId,
        SpriteSpecifier.Rsi rsi,
        HairGradientData gradient,
        bool displaced = false)
    {
        if (!Resolve(sprite, ref sprite.Comp))
            return;

        var shaderPrototype = displaced ? DisplacedShaderPrototype : ShaderPrototype;

        if (!_shaders.TryGetValue(sprite.Owner, out var layers))
        {
            layers = new Dictionary<string, GradientShader>();
            _shaders[sprite.Owner] = layers;
        }

        if (!layers.TryGetValue(layerId, out var entry) || entry.Prototype != shaderPrototype)
        {
            if (entry != null)
                entry.Instance.Dispose();

            entry = new GradientShader(shaderPrototype, _prototype.Index(shaderPrototype).InstanceUnique());
            layers[layerId] = entry;
        }

        var shader = entry.Instance;
        shader.SetParameter("rootsLab", ToOklab(gradient.Roots));
        shader.SetParameter("tipsLab", ToOklab(gradient.Tips));
        shader.SetParameter("gradientStyle", (int) gradient.Style);
        shader.SetParameter("gradientOffset", gradient.Offset);

        // The shader cannot tell which direction is drawn, so it compares UV against each direction's atlas frame.
        var state = _sprite.GetState(rsi);
        shader.SetParameter("frameWidth", (float) state.Size.X);
        shader.SetParameter("frameNorth", GetFrameUv(state, RsiDirection.North));
        shader.SetParameter("frameEast", GetFrameUv(state, RsiDirection.East));
        shader.SetParameter("frameWest", GetFrameUv(state, RsiDirection.West));

        sprite.Comp.LayerSetShader(layerId, shader, shaderPrototype.Id);
    }

    /// <summary>
    /// Removes and disposes any gradient shader attached to a layer.
    /// </summary>
    public void RemoveGradient(EntityUid uid, string layerId)
    {
        if (!_shaders.TryGetValue(uid, out var layers) || !layers.Remove(layerId, out var shader))
            return;

        DetachAndDispose(uid, layerId, shader.Instance);

        if (layers.Count == 0)
            _shaders.Remove(uid);
    }

    private void DetachAndDispose(EntityUid uid, string layerId, ShaderInstance shader)
    {
        if (TryComp<SpriteComponent>(uid, out var sprite) &&
            sprite.LayerMapTryGet(layerId, out var index, false) &&
            sprite[index] is SpriteComponent.Layer layer &&
            ReferenceEquals(layer.Shader, shader))
        {
            sprite.LayerSetShader(index, null, null);
        }

        shader.Dispose();
    }

    private static Vector3 ToOklab(Color color)
    {
        var lab = color.LabFromSrgb();
        return new Vector3(lab.X, lab.Y, lab.Z);
    }

    private static Vector4 GetFrameUv(RSI.State state, RsiDirection direction)
    {
        if (state.RsiDirections == RsiDirectionType.Dir1 ||
            state.GetFrame(direction, 0) is not AtlasTexture frame)
        {
            return NoFrame;
        }

        var size = frame.SourceTexture.Size;
        var region = frame.SubRegion;
        return new Vector4(
            region.Left / (float) size.X,
            (size.Y - region.Bottom) / (float) size.Y,
            region.Right / (float) size.X,
            (size.Y - region.Top) / (float) size.Y);
    }
}
