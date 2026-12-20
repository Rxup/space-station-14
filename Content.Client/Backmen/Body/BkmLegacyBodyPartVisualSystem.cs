using System.Linq;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Containers;

namespace Content.Client.Backmen.Body;

/// <summary>
/// Backmen: draws legacy <see cref="BodyPartComponent"/> items that do not have a
/// <see cref="VisualOrganComponent"/> on the matching humanoid layer when they are inserted into a body.
/// </summary>
/// <remarks>
/// Cybernetic and pizza limbs carry explicit <see cref="VisualOrganComponent"/> data, but ordinary legacy
/// body part prototypes (LeftArmHuman, HeadSkeleton, …) only have an item <see cref="SpriteComponent"/>.
/// Before the nubody migration the appearance system converted such items into the species base layer on
/// attach. This system reproduces that fallback from the item's own sprite and the body's current skin colour.
/// </remarks>
public sealed partial class BkmLegacyBodyPartVisualSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();

        // Global container-message subscriptions avoid competing with BodySystem's
        // BodyComponent/EntInsertedIntoContainerMessage subscription. Container messages also
        // arrive before a runtime-added OrganComponent is guaranteed to be networked.
        SubscribeLocalEvent<EntInsertedIntoContainerMessage>(OnContainerInserted);
        SubscribeLocalEvent<EntRemovedFromContainerMessage>(OnContainerRemoved);
        SubscribeLocalEvent<BodyPartComponent, BodyRelayedEvent<ApplyOrganProfileDataEvent>>(OnLegacyPartProfile);
    }

    private void OnContainerInserted(EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != BodyComponent.ContainerID
            || !HasComp<BodyComponent>(args.Container.Owner)
            || !TryComp<BodyPartComponent>(args.Entity, out var part))
            return;

        // Explicit visuals (nubody organs, cybernetic and pizza limbs) own their layer.
        if (HasComp<VisualOrganComponent>(args.Entity))
            return;

        ApplyLegacyVisual((args.Entity, part), args.Container.Owner);
    }

    private void OnContainerRemoved(EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != BodyComponent.ContainerID
            || !HasComp<VisualBodyComponent>(args.Container.Owner)
            || !TryComp<BodyPartComponent>(args.Entity, out var part)
            || HasComp<VisualOrganComponent>(args.Entity)
            || !TryGetLayer(part, out var layer))
            return;

        var body = args.Container.Owner;
        if (!TryComp<SpriteComponent>(body, out var sprite)
            || !_sprite.LayerMapTryGet((body, sprite), layer, out var index, false))
        {
            return;
        }

        // If another visual organ owns this layer, restore its appearance instead of blanking the layer.
        if (TryFindVisualOrgan(body, layer, out var visualOrgan))
        {
            _sprite.LayerSetData((body, sprite), index, visualOrgan.Comp.Data);
            return;
        }

        _sprite.LayerSetRsiState((body, sprite), index, RSI.StateId.Invalid);
    }

    private void OnLegacyPartProfile(Entity<BodyPartComponent> ent, ref BodyRelayedEvent<ApplyOrganProfileDataEvent> args)
    {
        if (HasComp<VisualOrganComponent>(ent))
            return;

        if (!TryResolveProfile(ent, args.Args, out var profile))
            return;

        ApplyLegacyVisual(ent, args.Body.Owner, profile.SkinColor);
    }

    /// <summary>
    /// The body's profile state is replicated through its visual organs. Re-colour legacy parts whenever one
    /// of those organs receives a new profile (e.g. a new skin colour) so they stay in sync with the body.
    /// </summary>
    public void RefreshLegacyParts(EntityUid body)
    {
        if (!TryComp<BodyComponent>(body, out var bodyComp) || bodyComp.Organs == null)
            return;

        foreach (var contained in bodyComp.Organs.ContainedEntities)
        {
            if (!HasComp<VisualOrganComponent>(contained) && TryComp<BodyPartComponent>(contained, out var part))
                ApplyLegacyVisual((contained, part), body);
        }
    }

    private void ApplyLegacyVisual(Entity<BodyPartComponent> ent, EntityUid target, Color? skinColor = null)
    {
        if (!HasComp<VisualBodyComponent>(target) || !TryGetLayer(ent.Comp, out var layer))
            return;

        if (!TryComp<SpriteComponent>(target, out var targetSprite)
            || !_sprite.LayerMapTryGet((target, targetSprite), layer, out var index, false))
        {
            return;
        }

        if (!TryGetPartLayerData(ent, out var data))
            return;

        data.Color = skinColor ?? ResolveSkinColor(target, layer);
        _sprite.LayerSetData((target, targetSprite), index, data);
    }

    private Color ResolveSkinColor(EntityUid body, HumanoidVisualLayers layer)
    {
        if (!TryComp<BodyComponent>(body, out var bodyComp) || bodyComp.Organs == null)
            return Color.White;

        Color? fallback = null;

        foreach (var organ in bodyComp.Organs.ContainedEntities)
        {
            if (!TryComp<VisualOrganComponent>(organ, out var visual))
                continue;

            if (TryComp<OrganComponent>(organ, out var organComp)
                && organComp.Category is { } category
                && category == "Chest")
            {
                return visual.Profile.SkinColor;
            }

            if (SharedVisualBodySystem.GetVisualOrganLayer(visual).Equals(layer))
                return visual.Profile.SkinColor;

            fallback ??= visual.Profile.SkinColor;
        }

        return fallback ?? Color.White;
    }

    private bool TryFindVisualOrgan(EntityUid body, HumanoidVisualLayers layer, out Entity<VisualOrganComponent> visualOrgan)
    {
        visualOrgan = default;

        if (!TryComp<BodyComponent>(body, out var bodyComp) || bodyComp.Organs == null)
            return false;

        foreach (var organ in bodyComp.Organs.ContainedEntities)
        {
            if (!TryComp<VisualOrganComponent>(organ, out var visual)
                || !SharedVisualBodySystem.GetVisualOrganLayer(visual).Equals(layer))
                continue;

            visualOrgan = (organ, visual);
            return true;
        }

        return false;
    }

    private bool TryResolveProfile(Entity<BodyPartComponent> ent, ApplyOrganProfileDataEvent args, out OrganProfileData profile)
    {
        // OrganComponent.Category is not networked, so on the client this only matches where the
        // prototype or base event provides the profile.
        if (TryComp<OrganComponent>(ent, out var organ)
            && organ.Category is { } category
            && args.Profiles is { } byCategory
            && byCategory.TryGetValue(category, out profile))
        {
            return true;
        }

        if (args.Base is { } data)
        {
            profile = data;
            return true;
        }

        if (args.Profiles is { } profiles)
        {
            // Mirrors the chest fallback used when reattaching a limb without its own profile.
            if (profiles.TryGetValue("Chest", out profile))
                return true;
        }

        profile = default;
        return false;
    }

    private bool TryGetPartLayerData(Entity<BodyPartComponent> ent, out PrototypeLayerData data)
    {
        data = default!;

        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return false;

        // Legacy body parts are single-sprite items. Reuse the sprite the item itself displays.
        var spriteLayer = sprite.AllLayers.FirstOrDefault();
        if (spriteLayer == null || !spriteLayer.RsiState.IsValid)
            return false;

        var rsi = spriteLayer.ActualRsi;
        if (rsi == null)
            return false;

        data = new PrototypeLayerData
        {
            RsiPath = rsi.Path.ToString(),
            State = spriteLayer.RsiState.Name,
        };
        return true;
    }

    private static bool TryGetLayer(BodyPartComponent part, out HumanoidVisualLayers layer)
    {
        switch (part.PartType)
        {
            case BodyPartType.Head:
                layer = HumanoidVisualLayers.Head;
                return true;
            case BodyPartType.Chest:
                layer = HumanoidVisualLayers.Chest;
                return true;
            case BodyPartType.Groin:
                layer = HumanoidVisualLayers.Groin;
                return true;
            case BodyPartType.Tail:
                layer = HumanoidVisualLayers.Tail;
                return true;
            case BodyPartType.Arm:
                return TryGetSideLayer(part.Symmetry, HumanoidVisualLayers.LArm, HumanoidVisualLayers.RArm, out layer);
            case BodyPartType.Hand:
                return TryGetSideLayer(part.Symmetry, HumanoidVisualLayers.LHand, HumanoidVisualLayers.RHand, out layer);
            case BodyPartType.Leg:
                return TryGetSideLayer(part.Symmetry, HumanoidVisualLayers.LLeg, HumanoidVisualLayers.RLeg, out layer);
            case BodyPartType.Foot:
                return TryGetSideLayer(part.Symmetry, HumanoidVisualLayers.LFoot, HumanoidVisualLayers.RFoot, out layer);
            default:
                layer = default;
                return false;
        }
    }

    private static bool TryGetSideLayer(
        BodyPartSymmetry symmetry,
        HumanoidVisualLayers left,
        HumanoidVisualLayers right,
        out HumanoidVisualLayers layer)
    {
        switch (symmetry)
        {
            case BodyPartSymmetry.Left:
                layer = left;
                return true;
            case BodyPartSymmetry.Right:
                layer = right;
                return true;
            default:
                layer = default;
                return false;
        }
    }
}
