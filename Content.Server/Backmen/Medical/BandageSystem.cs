using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Medical;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.Backmen.Medical;

/// <summary>
/// Leaves a temporary gauze marking on the body part treated with a bandage and
/// removes it when the dressing expires.
/// </summary>
public sealed partial class BandageSystem : EntitySystem
{
    [Dependency] private BkmBodySharedSystem _body = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototype = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BandageComponent, HealingAppliedEvent>(OnHealingApplied);
    }

    private void OnHealingApplied(Entity<BandageComponent> ent, ref HealingAppliedEvent args)
    {
        if (!TryComp<OrganComponent>(args.Woundable, out var organ)
            || organ.Category is not { } category)
            return;

        if (_body.GetMarkingsGroup(args.Woundable) is not { } group)
            return;

        if (TryComp<ActiveBandageComponent>(args.Woundable, out var active))
        {
            active.ExpiresAt = _timing.CurTime + ent.Comp.Duration;

            // The player may have changed appearance while bandaged. Restore a
            // missing dressing and take ownership for the new term; an existing
            // player-selected marking is left untouched.
            if (!_body.OrganHasMarking(args.Woundable, active.Layer, active.MarkingId))
            {
                if (!_body.CanHaveMarkingOnLayer(args.Woundable, active.Layer)
                    || !_prototype.HasIndex(active.MarkingId)
                    || !_body.AddMarking(args.Woundable, active.Layer, active.MarkingId))
                {
                    return;
                }

                active.OwnsMarking = true;
            }

            if (active.OwnsMarking)
                SetTemporaryMarking(args.Woundable, active.Layer, active.MarkingId, true);

            return;
        }

        if (GetBandageMarking(category.Id, group.Id) is not var (layer, markingId))
            return;

        if (!_body.CanHaveMarkingOnLayer(args.Woundable, layer)
            || !_prototype.HasIndex(markingId))
            return;

        var alreadyPresent = _body.OrganHasMarking(args.Woundable, layer, markingId);
        if (!alreadyPresent)
            _body.AddMarking(args.Woundable, layer, markingId);

        active = EnsureComp<ActiveBandageComponent>(args.Woundable);
        active.MarkingId = markingId;
        active.Layer = layer;
        active.ExpiresAt = _timing.CurTime + ent.Comp.Duration;
        active.OwnsMarking = !alreadyPresent;

        if (active.OwnsMarking)
            SetTemporaryMarking(args.Woundable, layer, markingId, true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ActiveBandageComponent>();
        while (query.MoveNext(out var uid, out var active))
        {
            if (now < active.ExpiresAt)
                continue;

            if (active.OwnsMarking)
                _body.RemoveMarking(uid, active.Layer, active.MarkingId);

            SetTemporaryMarking(uid, active.Layer, active.MarkingId, false);
            RemCompDeferred<ActiveBandageComponent>(uid);
        }
    }

    private void SetTemporaryMarking(
        EntityUid woundable,
        HumanoidVisualLayers layer,
        ProtoId<MarkingPrototype> markingId,
        bool temporary)
    {
        if (temporary)
        {
            var component = EnsureComp<TemporaryBodyMarkingComponent>(woundable);
            if (!component.IsTemporary(layer, markingId))
                component.Markings.Add(new TemporaryBodyMarking(layer, markingId));
            return;
        }

        if (!TryComp<TemporaryBodyMarkingComponent>(woundable, out var existing))
            return;

        existing.Markings.RemoveAll(marking => marking.Layer == layer && marking.MarkingId == markingId);
        if (existing.Markings.Count == 0)
            RemCompDeferred<TemporaryBodyMarkingComponent>(woundable);
    }

    private static (HumanoidVisualLayers Layer, ProtoId<MarkingPrototype> MarkingId)? GetBandageMarking(
        string category,
        string group)
    {
        var layer = category switch
        {
            "Head" => HumanoidVisualLayers.Head,
            "Chest" => HumanoidVisualLayers.Chest,
            "ArmLeft" => HumanoidVisualLayers.LArm,
            "ArmRight" => HumanoidVisualLayers.RArm,
            "HandLeft" => HumanoidVisualLayers.LHand,
            "HandRight" => HumanoidVisualLayers.RHand,
            "LegLeft" => HumanoidVisualLayers.LLeg,
            "LegRight" => HumanoidVisualLayers.RLeg,
            "FootLeft" => HumanoidVisualLayers.LFoot,
            "FootRight" => HumanoidVisualLayers.RFoot,
            _ => (HumanoidVisualLayers?) null,
        };

        if (layer is null)
            return null;

        var marking = (category, group) switch
        {
            ("Chest", "Moth") => "GauzeMothStomach",
            ("ArmLeft", "Moth") => "GauzeMothUpperArmLeft",
            ("ArmRight", "Moth") => "GauzeMothUpperArmRight",
            ("LegLeft", "Moth") => "GauzeMothUpperLegLeft",
            ("LegRight", "Moth") => "GauzeMothUpperLegRight",
            ("FootLeft", "Moth") => "GauzeMothLowerLegLeft",
            ("FootRight", "Moth") => "GauzeMothLowerLegRight",
            ("FootLeft", "Reptilian") => "GauzeLizardFootLeft",
            ("FootRight", "Reptilian") => "GauzeLizardFootRight",
            _ => null,
        };

        marking ??= category switch
        {
            "Head" => "GauzeHead",
            "Chest" => "GauzeStomach",
            "ArmLeft" => "GauzeLeftArm",
            "ArmRight" => "GauzeUpperArmRight",
            "HandLeft" => "GauzeBoxerWrapLeft",
            "HandRight" => "GauzeBoxerWrapRight",
            "LegLeft" => "GauzeUpperLegLeft",
            "LegRight" => "GauzeUpperLegRight",
            "FootLeft" => "GauzeLowerLegLeft",
            "FootRight" => "GauzeLowerLegRight",
            _ => null,
        };

        return marking is null ? null : (layer.Value, marking);
    }
}
