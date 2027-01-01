using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared.Armor;
using Content.Shared.Backmen.Armor;
using Content.Shared.Backmen.CCVar;
using Content.Shared.Backmen.Circulation;
using Content.Shared.Backmen.Surgery.Traumas.Components;
using Content.Shared.Backmen.Surgery.Pain.Components;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using JetBrains.Annotations;
using Robust.Shared.Containers;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Shared.Backmen.Surgery.Traumas.Systems;

public partial class TraumaSystem
{
    private const string TraumaContainerId = "Traumas";

    private float _nerveDamageThreshold = 0.7f;
    private float _arteryHitChance = 0.05f;
    private float _veinHitChance = 0.25f;

    private void InitProcess()
    {
        SubscribeLocalEvent<TraumaInflicterComponent, ComponentStartup>(OnTraumaInflicterStartup);

        Subs.CVar(_cfg, CCVars.NerveDamageThreshold, value => _nerveDamageThreshold = value, true);
        Subs.CVar(_cfg, CCVars.ArteryHitChance, value => _arteryHitChance = value, true);
        Subs.CVar(_cfg, CCVars.VeinHitChance, value => _veinHitChance = value, true);
    }

    private void OnTraumaInflicterStartup(
        Entity<TraumaInflicterComponent> woundEnt,
        ref ComponentStartup args)
    {
        woundEnt.Comp.TraumaContainer = Container.EnsureContainer<Container>(woundEnt, TraumaContainerId);
    }

    #region Public API

    public bool AnyTraumasBlockingHealing(
        EntityUid targetWoundable,
        WoundableComponent? woundableComp = null)
    {
        if (!WoundableQuery.Resolve(targetWoundable, ref woundableComp, false))
            return false;

        if (!TryGetWoundableTrauma(targetWoundable, out var traumas, woundableComp: woundableComp))
            return false;

        foreach (var trauma in traumas)
        {
            switch (trauma.Comp.TraumaType)
            {
                // start-backmen: chemical-healing
                // Surface wound healing (chemicals, gauze, etc.) can proceed while these are present;
                // bones and organs are repaired separately via surgery / passive regeneration.
                case TraumaType.BoneDamage:
                case TraumaType.OrganDamage:
                case TraumaType.NerveDamage:
                case TraumaType.VeinsDamage:
                    continue;
                // end-backmen: chemical-healing
                case TraumaType.Dismemberment:
                    return true;
                default:
                    return true;
            }
        }

        return false;
    }

    public virtual EntityUid AddTrauma(
        EntityUid target,
        Entity<WoundableComponent> holdingWoundable,
        Entity<TraumaInflicterComponent> inflicter,
        TraumaType traumaType,
        FixedPoint2 severity)
    {
        // Server-only execution
        return EntityUid.Invalid;
    }

    [PublicAPI]
    public virtual void RemoveTrauma(Entity<TraumaComponent> trauma)
    {
        // Server-only execution
    }

    [PublicAPI]
    public virtual void RemoveTrauma(
        Entity<TraumaComponent> trauma,
        Entity<TraumaInflicterComponent> inflicterWound)
    {
        // Server-only execution
    }

    [PublicAPI]
    public IEnumerable<Entity<TraumaComponent>> GetAllWoundTraumas(
        EntityUid woundInflicter,
        TraumaInflicterComponent? component = null)
    {
        if (!Resolve(woundInflicter, ref component, false))
            yield break;

        foreach (var trauma in component.TraumaContainer.ContainedEntities)
        {
            yield return (trauma, Comp<TraumaComponent>(trauma));
        }
    }

    [PublicAPI]
    public bool HasAssociatedTrauma(
        EntityUid woundInflicter,
        TraumaType? traumaType = null,
        TraumaInflicterComponent? component = null)
    {
        if (!Resolve(woundInflicter, ref component, false))
            return false;

        foreach (var trauma in GetAllWoundTraumas(woundInflicter, component))
        {
            if (trauma.Comp.TraumaTarget == null)
                continue;

            if (trauma.Comp.TraumaType != traumaType && traumaType != null)
                continue;

            return true;
        }

        return false;
    }

    [PublicAPI]
    public bool TryGetAssociatedTrauma(
        EntityUid woundInflicter,
        [NotNullWhen(true)] out List<Entity<TraumaComponent>>? traumas,
        TraumaType? traumaType = null,
        TraumaInflicterComponent? component = null)
    {
        traumas = null;
        if (!Resolve(woundInflicter, ref component, false))
            return false;

        traumas = new List<Entity<TraumaComponent>>();
        foreach (var trauma in GetAllWoundTraumas(woundInflicter, component))
        {
            if (trauma.Comp.TraumaTarget == null)
                continue;

            if (trauma.Comp.TraumaType != traumaType && traumaType != null)
                continue;

            traumas.Add(trauma);
        }

        return true;
    }

    [PublicAPI]
    public bool HasWoundableTrauma(
        EntityUid woundable,
        TraumaType? traumaType = null,
        WoundableComponent? woundableComp = null)
    {
        if (!Resolve(woundable, ref woundableComp, false))
            return false;

        foreach (var woundEnt in Wound.GetWoundableWounds(woundable, woundableComp))
        {
            if (!TryComp<TraumaInflicterComponent>(woundEnt, out var inflicterComp))
                continue;

            if (HasAssociatedTrauma(woundEnt, traumaType, inflicterComp))
                return true;
        }

        return false;
    }

    [PublicAPI]
    public bool TryGetWoundableTrauma(
        EntityUid woundable,
        [NotNullWhen(true)] out List<Entity<TraumaComponent>>? traumas,
        TraumaType? traumaType = null,
        WoundableComponent? woundableComp = null)
    {
        traumas = null;
        if (!Resolve(woundable, ref woundableComp, false))
            return false;

        traumas = new List<Entity<TraumaComponent>>();
        foreach (var woundEnt in Wound.GetWoundableWounds(woundable, woundableComp))
        {
            if (!TryComp<TraumaInflicterComponent>(woundEnt, out var inflicterComp))
                continue;

            if (TryGetAssociatedTrauma(woundEnt, out var traumasFound, traumaType, inflicterComp))
                traumas.AddRange(traumasFound);
        }

        return traumas.Count > 0;
    }

    [PublicAPI]
    public bool HasBodyTrauma(
        EntityUid body,
        TraumaType? traumaType = null,
        BodyComponent? bodyComp = null)
    {
        return Resolve(body, ref bodyComp, false) && Body.GetWoundableTargets(body, bodyComp).Any(id => HasWoundableTrauma(id, traumaType));
    }

    [PublicAPI]
    public bool TryGetBodyTraumas(
        EntityUid body,
        [NotNullWhen(true)] out List<Entity<TraumaComponent>>? traumas,
        TraumaType? traumaType = null,
        BodyComponent? bodyComp = null)
    {
        traumas = null;
        if (!Resolve(body, ref bodyComp, false))
            return false;

        traumas = new List<Entity<TraumaComponent>>();
        foreach (var woundable in Body.GetWoundableTargets(body, bodyComp))
        {
            if (TryGetWoundableTrauma(woundable, out var traumasFound, traumaType))
                traumas.AddRange(traumasFound);
        }

        return traumas.Count > 0;
    }

    [PublicAPI]
    public List<TraumaType> RandomTraumaChance(
        EntityUid target,
        Entity<TraumaInflicterComponent> woundInflicter,
        FixedPoint2 severity,
        WoundableComponent? woundable = null)
    {
        var traumaList = new List<TraumaType>();
        if (!Resolve(target, ref woundable, false))
            return traumaList;

        if (woundInflicter.Comp.AllowedTraumas.Contains(TraumaType.BoneDamage) &&
            RandomBoneTraumaChance((target, woundable), woundInflicter))
            traumaList.Add(TraumaType.BoneDamage);

        if (woundInflicter.Comp.AllowedTraumas.Contains(TraumaType.NerveDamage) &&
            RandomNerveDamageChance((target, woundable), woundInflicter))
            traumaList.Add(TraumaType.NerveDamage);

        if (woundInflicter.Comp.AllowedTraumas.Contains(TraumaType.OrganDamage) &&
            RandomOrganTraumaChance((target, woundable), woundInflicter))
            traumaList.Add(TraumaType.OrganDamage);

        if (woundInflicter.Comp.AllowedTraumas.Contains(TraumaType.VeinsDamage) &&
            RandomVeinsTraumaChance((target, woundable), woundInflicter))
            traumaList.Add(TraumaType.VeinsDamage);

        if (woundInflicter.Comp.AllowedTraumas.Contains(TraumaType.Dismemberment) &&
            RandomDismembermentTraumaChance((target, woundable), woundInflicter))
            traumaList.Add(TraumaType.Dismemberment);

        return traumaList;
    }

    /// <summary>
    /// Rolls for a vascular injury. The arterial and venous base chances are
    /// combined, then armour and helmets reduce the total with the same trauma
    /// deduction as organ trauma. The artery/vein split is chosen separately.
    /// </summary>
    [PublicAPI]
    public bool RandomVeinsTraumaChance(Entity<WoundableComponent> target, Entity<TraumaInflicterComponent> woundInflicter)
    {
        if (!woundInflicter.Comp.AllowedTraumas.Contains(TraumaType.VeinsDamage) ||
            !HasComp<BleedInflicterComponent>(woundInflicter))
            return false;

        if (!TryGetWoundableTraumaContext(target, out var bodyUid, out var partType, out _))
            return false;

        var deduction = GetTraumaChanceDeduction(
            woundInflicter,
            bodyUid,
            target,
            Comp<WoundComponent>(woundInflicter).WoundSeverityPoint,
            TraumaType.VeinsDamage,
            partType);

        var chance = FixedPoint2.Clamp(
            FixedPoint2.New(_arteryHitChance + _veinHitChance)
            - deduction
            + target.Comp.PassiveTraumaChances[TraumaType.VeinsDamage],
            0,
            1);

        return Random.Prob((float) chance);
    }

    /// <summary>
    /// Picks the injured vessel after a vascular trauma roll succeeded.
    /// The default 0.05 arterial / 0.25 venous split makes the arterial hit
    /// chance about five percent on an unarmoured wound hit.
    /// </summary>
    [PublicAPI]
    public BloodVesselKind RollVesselKind()
    {
        var total = _arteryHitChance + _veinHitChance;
        if (total <= 0f)
            return BloodVesselKind.Vein;

        return Random.Prob(Math.Clamp(_arteryHitChance / total, 0f, 1f))
            ? BloodVesselKind.Artery
            : BloodVesselKind.Vein;
    }

    [PublicAPI]
    public FixedPoint2 GetArmourChanceDeduction(EntityUid body, Entity<TraumaInflicterComponent> inflicter, TraumaType traumaType, BodyPartType coverage)
    {
        var deduction = FixedPoint2.Zero;
        foreach (var ent in _inventory.GetHandOrInventoryEntities(body, SlotFlags.WITHOUT_POCKET))
        {
            if (!TryComp<ArmorComponent>(ent, out var armour))
                continue;

            // Vascular protection is deliberately identical to organ protection:
            // use the armour's OrganDamage deduction, and let a wound that allows
            // armour to deduct organ trauma do the same for vessels.
            var deductionType = traumaType == TraumaType.VeinsDamage
                ? TraumaType.OrganDamage
                : traumaType;

            var allowsDeduction = inflicter.Comp.AllowArmourDeduction.Contains(traumaType)
                || traumaType == TraumaType.VeinsDamage
                && inflicter.Comp.AllowArmourDeduction.Contains(TraumaType.OrganDamage);

            if (!allowsDeduction && armour.TraumaDeductions.GetValueOrDefault(deductionType) >= FixedPoint2.Zero)
                continue;

            if (armour.ArmorCoverage.Contains(coverage))
            {
                deduction += ArmorBalance.GetEffectiveTraumaDeduction(
                    armour.TraumaDeductions.GetValueOrDefault(deductionType));
            }
        }

        return deduction;
    }

    [PublicAPI]
    public FixedPoint2 GetTraumaChanceDeduction(
        Entity<TraumaInflicterComponent> inflicter,
        EntityUid body,
        EntityUid traumaTarget,
        FixedPoint2 severity,
        TraumaType traumaType,
        BodyPartType coverage)
    {
        var deduction = FixedPoint2.Zero;
        deduction += GetArmourChanceDeduction(body, inflicter, traumaType, coverage);

        var traumaDeductionEvent = new TraumaChanceDeductionEvent(severity, traumaType, 0);
        RaiseLocalEvent(traumaTarget, ref traumaDeductionEvent);

        deduction += traumaDeductionEvent.ChanceDeduction;

        return deduction;
    }

    #endregion

    #region Trauma Chance Randoming

    [PublicAPI]
    public bool RandomBoneTraumaChance(Entity<WoundableComponent> target, Entity<TraumaInflicterComponent> woundInflicter)
    {
        if (!Body.TryGetWoundableBodyPartInfo(target, out var bodyUid, out var partType, out _))
            return false;

        var bone = target.Comp.Bone.ContainedEntities.FirstOrNull();
        if (bone == null || !TryComp<BoneComponent>(bone, out var boneComp))
            return false;

        if (boneComp.BoneSeverity == BoneSeverity.Broken)
            return false;

        var deduction = GetTraumaChanceDeduction(
            woundInflicter,
            bodyUid,
            target,
            Comp<WoundComponent>(woundInflicter).WoundSeverityPoint,
            TraumaType.BoneDamage,
            partType);

        // We do complete random to get the chance for trauma to happen,
        // We combine multiple parameters and do some math, to get the chance.
        // Even if we get 0.1 damage there's still a chance for injury to be applied, but with the extremely low chance.
        // The more damage, the bigger is the chance.
        var chance = FixedPoint2.Clamp(
            target.Comp.IntegrityCap / (target.Comp.WoundableIntegrity + boneComp.BoneIntegrity)
             * _boneTraumaChanceMultipliers[target.Comp.WoundableSeverity]
             - deduction
             + woundInflicter.Comp.TraumasChances[TraumaType.BoneDamage]
             + target.Comp.PassiveTraumaChances[TraumaType.BoneDamage],
            0,
            1);

        return Random.Prob((float) chance);
    }

    [PublicAPI]
    public bool RandomNerveDamageChance(
        Entity<WoundableComponent> target,
        Entity<TraumaInflicterComponent> woundInflicter)
    {
        if (!Body.TryGetWoundableBodyPartInfo(target, out var bodyUid, out var partType, out _))
            return false;

        if (!TryComp<NerveOrganComponent>(target, out var nerve) || nerve.PainFeels < 0.2f)
            return false;

        var deduction = GetTraumaChanceDeduction(
            woundInflicter,
            bodyUid,
            target,
            Comp<WoundComponent>(woundInflicter).WoundSeverityPoint,
            TraumaType.NerveDamage,
            partType);

        // Same shape as the original ReBELL chance, but addressed through the nubody host.
        var chance = FixedPoint2.Clamp(
            target.Comp.WoundableIntegrity / target.Comp.IntegrityCap / 20
            - deduction
            + woundInflicter.Comp.TraumasChances[TraumaType.NerveDamage],
            0,
            1);

        return Random.Prob((float) chance);
    }

    [PublicAPI]
    public bool RandomOrganTraumaChance(
        Entity<WoundableComponent> target,
        Entity<TraumaInflicterComponent> woundInflicter)
    {
        if (!TryGetWoundableTraumaContext(target, out var bodyUid, out var partType, out var totalIntegrity))
            return false;

        if (totalIntegrity <= 0)
            return false;

        var deduction = GetTraumaChanceDeduction(
            woundInflicter,
            bodyUid,
            target,
            Comp<WoundComponent>(woundInflicter).WoundSeverityPoint,
            TraumaType.OrganDamage,
            partType);

        if (target.Comp.WoundableIntegrity <= 0)
            return false;

        // organ damage is like, very deadly, but not yet
        // so like, like, yeah, we don't want a disabler to induce some EVIL ASS organ damage with a 0,000001% chance and ruin your round
        // Very unlikely to happen if your woundables are in a good condition
        var chance =
            FixedPoint2.Clamp(
                target.Comp.IntegrityCap / target.Comp.WoundableIntegrity / totalIntegrity
                - deduction
                + woundInflicter.Comp.TraumasChances[TraumaType.OrganDamage]
                + target.Comp.PassiveTraumaChances[TraumaType.OrganDamage],
                0,
                1);

        return Random.Prob((float) chance);
    }

    [PublicAPI]
    public bool RandomDismembermentTraumaChance(
        Entity<WoundableComponent> target,
        Entity<TraumaInflicterComponent> woundInflicter)
    {
        if (!Body.TryGetWoundableBodyPartInfo(target, out var bodyUid, out var partType, out _))
            return false;

        var parentWoundable = target.Comp.ParentWoundable;
        if (!parentWoundable.HasValue)
            return false;

        var deduction = GetTraumaChanceDeduction(
            woundInflicter,
            bodyUid,
            target,
            Comp<WoundComponent>(woundInflicter).WoundSeverityPoint,
            TraumaType.Dismemberment,
            partType);

        var bonePenalty = FixedPoint2.New(0.1);

        // Broken bones increase the chance of your limb getting delimbed
        var bone = target.Comp.Bone.ContainedEntities.FirstOrNull();
        if (TryComp<BoneComponent>(bone, out var boneComp))
        {
            if (boneComp.BoneSeverity != BoneSeverity.Broken)
            {
                bonePenalty = boneComp.BoneIntegrity / boneComp.IntegrityCap;
            }
        }

        // random-y but not so random-y like bones. Heavily depends on woundable state and damage
        var chance =
            FixedPoint2.Clamp(
                1 - target.Comp.WoundableIntegrity / target.Comp.IntegrityCap * bonePenalty
                - deduction
                + woundInflicter.Comp.TraumasChances[TraumaType.Dismemberment]
                + target.Comp.PassiveTraumaChances[TraumaType.Dismemberment],
                0,
                1);
        // getting hit again increases the chance

        return Random.Prob((float) chance);
    }

    private bool TryGetWoundableTraumaContext(
        EntityUid woundable,
        out EntityUid bodyUid,
        out BodyPartType partType,
        out FixedPoint2 totalOrganIntegrity)
    {
        bodyUid = default;
        partType = BodyPartType.Chest;
        totalOrganIntegrity = FixedPoint2.Zero;

        if (TryComp<OrganComponent>(woundable, out var organ) && organ.Body is { } body)
        {
            bodyUid = body;
            if (organ.Category is { } category
                && SurgeryBodyPartMapping.TryGetBodyPartType(category, out var mappedType, out _))
            {
                partType = mappedType;
            }

            totalOrganIntegrity = Body.GetOrgansForWoundable(woundable)
                .Aggregate(FixedPoint2.Zero, (current, o) => current + o.Component.OrganIntegrity);
            return true;
        }

        if (!TryComp<BodyPartComponent>(woundable, out var bodyPart) || !bodyPart.Body.HasValue)
            return false;

        // Leftover BodyPartComponent item metadata without organ lifecycle.
        bodyUid = bodyPart.Body.Value;
        partType = bodyPart.PartType;
        totalOrganIntegrity = FixedPoint2.Zero;
        return true;
    }

    #endregion
}
