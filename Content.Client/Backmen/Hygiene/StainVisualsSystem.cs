using System.Numerics;
using Content.Client.Clothing;
using Content.Client.Items.Systems;
using Content.Shared.Backmen.Hygiene;
using Content.Shared.Clothing;
using Content.Shared.Hands;
using Content.Shared.Humanoid;
using Content.Shared.Item;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Utility;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.Backmen.Hygiene;

/// <summary>
/// Adds procedural stain layers to stained items, worn clothing and mob skin.
/// </summary>
public sealed partial class StainVisualsSystem : EntitySystem
{
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;
    [Dependency] private EntityQuery<HumanoidProfileComponent> _humanoidQuery = default!;

    private const float MinIntensity = 0.008f;
    private const string ColorParameter = "stainColor";
    private const string SeedParameter = "stainSeed";
    private const string SizeParameter = "stainSize";
    private const string GrainParameter = "stainGrain";
    private const string DisplacedParameter = "displaced";
    private const string TurnParameter = "stainTurn";
    private const float QuarterTurn = 0.25f;

    private static readonly ProtoId<ShaderPrototype> DisplacedDraw = "DisplacedDraw";
    private static readonly ProtoId<ShaderPrototype> StainShader = "Stain";
    private static readonly TimeSpan SyncInterval = TimeSpan.FromSeconds(0.5f);

    private static readonly HumanoidVisualLayers[] SkinLayers =
    {
        HumanoidVisualLayers.Chest,
        HumanoidVisualLayers.Head,
        HumanoidVisualLayers.RArm,
        HumanoidVisualLayers.LArm,
        HumanoidVisualLayers.RHand,
        HumanoidVisualLayers.LHand,
        HumanoidVisualLayers.RLeg,
        HumanoidVisualLayers.LLeg,
        HumanoidVisualLayers.RFoot,
        HumanoidVisualLayers.LFoot,
    };

    private static readonly StainFit BodyFit = new(0.85f, 1f);
    private static readonly StainFit SkinFit = new(0.75f, 1f);
    private static readonly StainFit ItemFit = new(0.6f, 0.75f);
    private static readonly StainFit SmallFit = new(0.5f, 0.5f);

    private static readonly HashSet<string> BodySlots = new() { "outerClothing", "jumpsuit", "back", "suitstorage" };

    private const string LayerKeyPrefix = "stain";
    private const string LayerKeySuffix = "-stain";
    private const string SkinPrefix = "stain-skin-";
    private static readonly string[] SkinKeys = BuildSkinKeys();

    private readonly List<string> _itemKeys = new();
    private readonly List<(string, PrototypeLayerData)> _layerScratch = new();
    private readonly HashSet<int> _stainIndices = new();
    private readonly Dictionary<EntityUid, StainedSprite> _stained = new();
    private readonly List<EntityUid> _staleStained = new();
    private readonly List<EntityUid> _closedStained = new();
    private TimeSpan _nextSync;

    private readonly record struct StainFit(float Grain, float Curve);
    private readonly record struct StainFacing(RsiDirection Cardinal, RsiDirection Diagonal);

    private static string[] BuildSkinKeys()
    {
        var keys = new string[SkinLayers.Length];
        for (var i = 0; i < keys.Length; i++)
            keys[i] = $"{SkinPrefix}{SkinLayers[i]}";
        return keys;
    }

    private static int CountLayers(SpriteComponent sprite)
    {
        var count = 0;
        foreach (var _ in sprite.AllLayers)
            count++;
        return count;
    }

    private sealed class StainedSprite
    {
        public readonly Dictionary<string, ShaderInstance> Instances = new();
        public StainFacing Facing;
    }

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(TransformSystem));

        SubscribeLocalEvent<StainableComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<StainableComponent, AfterAutoHandleStateEvent>(OnHandleState);
        SubscribeLocalEvent<StainableComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<StainableComponent, EquipmentVisualsUpdatedEvent>(OnEquipmentVisualsUpdated);
        SubscribeLocalEvent<StainableComponent, HeldVisualsUpdatedEvent>(OnHeldVisualsUpdated);
        SubscribeLocalEvent<StainableComponent, GetEquipmentVisualsEvent>(OnEquipmentVisuals, after: new[] { typeof(ClientClothingSystem) });
        SubscribeLocalEvent<StainableComponent, GetInhandVisualsEvent>(OnInhandVisuals, after: new[] { typeof(ItemSystem) });
    }

    private void OnStartup(Entity<StainableComponent> ent, ref ComponentStartup args)
    {
        Refresh(ent);
    }

    private void OnHandleState(Entity<StainableComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Refresh(ent);
    }

    private void OnShutdown(Entity<StainableComponent> ent, ref ComponentShutdown args)
    {
        Release(ent.Owner);

        if (TerminatingOrDeleted(ent))
            return;

        RemoveLayers(ent);
        _item.VisualsChanged(ent);
    }

    private void Release(EntityUid uid)
    {
        if (!_stained.Remove(uid, out var stained))
            return;

        foreach (var instance in stained.Instances.Values)
            instance.Dispose();
        stained.Instances.Clear();
    }

    private void OnEquipmentVisualsUpdated(Entity<StainableComponent> ent, ref EquipmentVisualsUpdatedEvent args)
    {
        ApplyWorn(args.Equipee, ent, args.RevealedLayers, BodySlots.Contains(args.Slot) ? BodyFit : SmallFit);
    }

    private void OnHeldVisualsUpdated(Entity<StainableComponent> ent, ref HeldVisualsUpdatedEvent args)
    {
        ApplyWorn(args.User, ent, args.RevealedLayers, ItemFit);
    }

    private void OnEquipmentVisuals(Entity<StainableComponent> ent, ref GetEquipmentVisualsEvent args)
    {
        AddLayers(args.Layers, ent);
    }

    private void OnInhandVisuals(Entity<StainableComponent> ent, ref GetInhandVisualsEvent args)
    {
        AddLayers(args.Layers, ent);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        UpdateFacing();

        var now = _timing.RealTime;
        if (now < _nextSync)
            return;

        _nextSync = now + SyncInterval;
        var query = EntityQueryEnumerator<StainableComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var stain, out var sprite))
        {
            if (!sprite.Visible || stain.Intensity < MinIntensity)
                continue;

            SyncLayers((uid, stain, sprite));
        }

        _staleStained.Clear();
        foreach (var uid in _stained.Keys)
        {
            if (TerminatingOrDeleted(uid))
                _staleStained.Add(uid);
        }

        foreach (var uid in _staleStained)
            Release(uid);
    }

    private void UpdateFacing()
    {
        if (_stained.Count == 0)
            return;

        _closedStained.Clear();
        foreach (var (uid, stained) in _stained)
        {
            if (!_spriteQuery.TryComp(uid, out var sprite))
            {
                _closedStained.Add(uid);
                continue;
            }

            List<string>? staleKeys = null;
            foreach (var key in stained.Instances.Keys)
            {
                if (!_sprite.LayerMapTryGet((uid, sprite), key, out _, false))
                    (staleKeys ??= new List<string>()).Add(key);
            }

            if (staleKeys != null)
            {
                foreach (var key in staleKeys)
                {
                    if (stained.Instances.Remove(key, out var instance))
                        instance.Dispose();
                }
            }

            if (stained.Instances.Count == 0)
            {
                _closedStained.Add(uid);
                continue;
            }

            if (!sprite.Visible)
                continue;

            var facing = GetFacing((uid, sprite));
            if (stained.Facing == facing)
                continue;

            stained.Facing = facing;
            foreach (var (key, instance) in stained.Instances)
            {
                if (_sprite.LayerMapTryGet((uid, sprite), key, out var index, false)
                    && sprite[index] is SpriteComponent.Layer layer)
                    instance.SetParameter(TurnParameter, GetTurn(layer, facing));
            }
        }

        foreach (var uid in _closedStained)
            Release(uid);
        _closedStained.Clear();
    }

    private StainFacing GetFacing(Entity<SpriteComponent> ent)
    {
        if (ent.Comp.EnableDirectionOverride)
        {
            var direction = ent.Comp.DirectionOverride;
            return new StainFacing(direction.Convert(RsiDirectionType.Dir4), direction.Convert(RsiDirectionType.Dir8));
        }

        var angle = (_transform.GetWorldRotation(ent) + _eye.CurrentEye.Rotation).Reduced().FlipPositive();
        return new StainFacing(
            SpriteComponent.Layer.GetDirection(RsiDirectionType.Dir4, angle),
            SpriteComponent.Layer.GetDirection(RsiDirectionType.Dir8, angle));
    }

    private static float GetTurn(SpriteComponent.Layer layer, StainFacing facing)
    {
        if (layer.ActualRsi is not { } rsi || !rsi.TryGetState(layer.State, out var state))
            return 0f;

        var direction = state.RsiDirections switch
        {
            RsiDirectionType.Dir4 => facing.Cardinal,
            RsiDirectionType.Dir8 => facing.Diagonal,
            _ => RsiDirection.South,
        };

        var turns = direction.OffsetRsiDir(layer.DirOffset) switch
        {
            RsiDirection.SouthEast => -0.5f,
            RsiDirection.East => -1f,
            RsiDirection.NorthEast => -1.5f,
            RsiDirection.North => -2f,
            RsiDirection.NorthWest => 1.5f,
            RsiDirection.West => 1f,
            RsiDirection.SouthWest => 0.5f,
            _ => 0f,
        };

        return MathF.Round(turns * rsi.Size.X * QuarterTurn);
    }

    private void Refresh(Entity<StainableComponent> ent)
    {
        if (_spriteQuery.TryComp(ent.Owner, out var sprite))
            SyncLayers((ent.Owner, ent.Comp, sprite));

        _item.VisualsChanged(ent);
    }

    private static bool Active(StainableComponent stain)
    {
        return stain.Intensity >= MinIntensity;
    }

    private void AddLayers(List<(string, PrototypeLayerData)> layers, Entity<StainableComponent> ent)
    {
        if (!Active(ent.Comp) || layers.Count == 0)
            return;

        _layerScratch.Clear();
        _layerScratch.AddRange(layers);
        layers.Clear();

        foreach (var (key, data) in _layerScratch)
        {
            layers.Add((key, data));
            if (data.Shader == null)
                layers.Add(($"{key}{LayerKeySuffix}", CopyLayer(data)));
        }
    }

    private static PrototypeLayerData CopyLayer(PrototypeLayerData data)
    {
        return new PrototypeLayerData
        {
            RsiPath = data.RsiPath,
            State = data.State,
            TexturePath = data.TexturePath,
            Scale = data.Scale,
            Rotation = data.Rotation,
            Offset = data.Offset,
            Visible = data.Visible,
            Shader = StainShader,
            Color = data.Color,
            RenderingStrategy = data.RenderingStrategy,
        };
    }

    private void SyncLayers(Entity<StainableComponent, SpriteComponent> ent)
    {
        if (!Active(ent.Comp1))
        {
            RemoveLayers((ent.Owner, ent.Comp1));
            return;
        }

        if (_humanoidQuery.HasComp(ent.Owner))
            SyncSkin(ent);
        else
            SyncItem(ent);
    }

    private string ItemKey(int index)
    {
        while (_itemKeys.Count <= index)
            _itemKeys.Add($"{LayerKeyPrefix}-{_itemKeys.Count}");

        return _itemKeys[index];
    }

    private void SyncItem(Entity<StainableComponent, SpriteComponent> ent)
    {
        var spriteEnt = (ent.Owner, ent.Comp2);
        _stainIndices.Clear();
        foreach (var key in _itemKeys)
        {
            if (_sprite.LayerMapTryGet(spriteEnt, key, out var index, false))
                _stainIndices.Add(index);
        }

        var count = CountLayers(ent.Comp2);
        var ordinal = 0;
        for (var i = 0; i < count; i++)
        {
            if (_stainIndices.Contains(i) || ent.Comp2[i] is not SpriteComponent.Layer layer)
                continue;

            SetLayer(ent, ItemKey(ordinal++), layer, null, ItemFit);
        }

        for (var i = ordinal; i < _itemKeys.Count; i++)
            _sprite.RemoveLayer(spriteEnt, _itemKeys[i], false);
    }

    private void SyncSkin(Entity<StainableComponent, SpriteComponent> ent)
    {
        var spriteEnt = (ent.Owner, ent.Comp2);
        for (var i = 0; i < SkinLayers.Length; i++)
        {
            if (!_sprite.LayerMapTryGet(spriteEnt, SkinLayers[i], out var index, false)
                || ent.Comp2[index] is not SpriteComponent.Layer layer)
            {
                _sprite.RemoveLayer(spriteEnt, SkinKeys[i], false);
                continue;
            }

            SetLayer(ent, SkinKeys[i], layer, index + 1, SkinFit);
        }
    }

    private void SetLayer(
        Entity<StainableComponent, SpriteComponent> ent,
        string key,
        SpriteComponent.Layer source,
        int? insertAt,
        StainFit fit)
    {
        var spriteEnt = (ent.Owner, ent.Comp2);
        if (source.ActualRsi is not { } rsi || !source.Visible || source.ShaderPrototype != null)
        {
            if (_sprite.LayerMapTryGet(spriteEnt, key, out var hidden, false))
                _sprite.LayerSetVisible(spriteEnt, hidden, false);
            return;
        }

        if (!_sprite.LayerMapTryGet(spriteEnt, key, out var index, false))
        {
            index = insertAt ?? CountLayers(ent.Comp2);
            _sprite.AddBlankLayer(spriteEnt, index);
            _sprite.LayerMapSet(spriteEnt, key, index);
        }

        if (ent.Comp2[index] is not SpriteComponent.Layer layer)
            return;

        var matches = Matches(layer, source);
        if (!matches)
        {
            _sprite.LayerSetData(spriteEnt, index, new PrototypeLayerData
            {
                RsiPath = rsi.Path.ToString(),
                State = source.State.Name,
                Scale = source.Scale,
                Rotation = source.Rotation,
                Offset = source.Offset,
                Visible = true,
                Shader = StainShader,
                Color = source.Color,
                RenderingStrategy = source.RenderingStrategy,
            });
            _sprite.LayerSetDirOffset(spriteEnt, index, source.DirOffset);
        }

        if ((!matches || layer.AnimationFrame != source.AnimationFrame) && rsi.TryGetState(source.State, out _))
            _sprite.LayerSetAnimationTime(spriteEnt, index, source.AnimationTime);

        ApplyShader((ent.Owner, ent.Comp2), index, key, (ent.Owner, ent.Comp1), fit);
    }

    private static bool Matches(SpriteComponent.Layer layer, SpriteComponent.Layer source)
    {
        return layer.Visible
               && layer.ActualRsi == source.ActualRsi
               && layer.State == source.State
               && layer.Scale == source.Scale
               && layer.Rotation == source.Rotation
               && layer.Offset == source.Offset
               && layer.DirOffset == source.DirOffset
               && layer.RenderingStrategy == source.RenderingStrategy
               && layer.Color == source.Color;
    }

    private void RemoveLayers(Entity<StainableComponent> ent)
    {
        if (!_spriteQuery.TryComp(ent.Owner, out var sprite))
            return;

        var spriteEnt = (ent.Owner, sprite);
        foreach (var key in _itemKeys)
            _sprite.RemoveLayer(spriteEnt, key, false);
        foreach (var key in SkinKeys)
            _sprite.RemoveLayer(spriteEnt, key, false);
    }

    private void ApplyWorn(
        EntityUid wearer,
        Entity<StainableComponent> stain,
        HashSet<string> keys,
        StainFit fit)
    {
        if (!_spriteQuery.TryComp(wearer, out var sprite))
            return;

        foreach (var key in keys)
        {
            if (key.EndsWith(LayerKeySuffix)
                && _sprite.LayerMapTryGet((wearer, sprite), key, out var index, false))
                ApplyShader((wearer, sprite), index, key, stain, fit);
        }
    }

    private void ApplyShader(
        Entity<SpriteComponent> owner,
        int index,
        string key,
        Entity<StainableComponent> stain,
        StainFit fit)
    {
        if (owner.Comp[index] is not SpriteComponent.Layer layer
            || GetInstance(owner, key) is not { } instance)
            return;

        var color = stain.Comp.Color.WithAlpha(Math.Clamp(stain.Comp.Intensity, 0f, 1f));
        var size = layer.ActualRsi?.Size.X ?? EyeManager.PixelsPerMeter;
        instance.SetParameter(ColorParameter, color.WithAlpha(MathF.Pow(color.A, fit.Curve)));
        instance.SetParameter(SizeParameter, (float) size);
        instance.SetParameter(GrainParameter, fit.Grain * size / EyeManager.PixelsPerMeter);
        instance.SetParameter(TurnParameter, GetTurn(layer, GetFacing(owner)));
        instance.SetParameter(DisplacedParameter, layer.ShaderPrototype == DisplacedDraw ? 1f : 0f);
        owner.Comp.LayerSetShader(index, instance, StainShader);
    }

    private ShaderInstance? GetInstance(EntityUid owner, string layerKey)
    {
        var stained = _stained.GetOrNew(owner);
        if (stained.Instances.TryGetValue(layerKey, out var instance))
            return instance;

        if (!_proto.Resolve(StainShader, out var proto))
            return null;

        instance = proto.InstanceUnique();
        var hash = unchecked((uint) GetNetEntity(owner).Id * 2654435761u);
        instance.SetParameter(SeedParameter, new Vector2(hash % 251, (hash >> 9) % 251));
        stained.Instances[layerKey] = instance;
        return instance;
    }
}
