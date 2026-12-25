using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server.Backmen.Body;
using Content.Server.Backmen.Surgery.Pain.Systems; // backmen: phantom-pain-fix
using Content.Shared.Backmen.CCVar;
using Content.Shared.Backmen.Body;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Backmen.Surgery.Traumas.Components;
using Content.Shared.Backmen.Surgery.Wounds;
using Content.Shared.Backmen.Body.OrganRelations;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Backmen.Surgery.Wounds.Systems;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Body.Part;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Backmen.Surgery.Wounds.Systems;

public sealed partial class ServerWoundSystem : WoundSystem
{
    private float _medicalHealingTickrate = 0.5f;

    private float _woundScarChance;
    private float _woundTransferPart;
    private int _destroyWoundableDepth;

    private readonly EntProtoId BluntWoundId = "Blunt";

    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private ServerPainSystem _pain = default!; // backmen: phantom-pain-fix

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(Cfg, CCVars.MedicalHealingTickrate, val => _medicalHealingTickrate = val, true);
        Subs.CVar(Cfg, CCVars.WoundScarChance, val => _woundScarChance = val, true);
        Subs.CVar(Cfg, CCVars.WoundTransferPart, val => _woundTransferPart = val, true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var timeToHeal = 1 / _medicalHealingTickrate;
        var query = EntityQueryEnumerator<WoundableComponent, MetaDataComponent>();
        while (query.MoveNext(out var ent, out var woundable, out var metaData))
        {
            if (Paused(ent, metaData))
                continue;

            if (woundable.Wounds == null || woundable.Wounds.Count == 0)
                continue;

            EntityUid? body = null;
            if (TryComp<OrganComponent>(ent, out var organ))
                body = organ.Body;
            else if (TryComp<BodyPartComponent>(ent, out var bodyPart))
                body = bodyPart.Body;

            if (body is not { } bodyUid || MobState.IsDead(bodyUid))
                continue;

            if (woundable.WoundableSeverity is WoundableSeverity.Critical or WoundableSeverity.Loss)
                continue;

            woundable.HealingRateAccumulated += frameTime;
            if (woundable.HealingRateAccumulated < timeToHeal)
                continue;

            woundable.HealingRateAccumulated -= timeToHeal;

            var bleedWounds = GetWoundableWoundsWithComp<BleedInflicterComponent>(ent, woundable).ToArray();
            var bleedingAmount = bleedWounds.Aggregate(FixedPoint2.Zero,
                    (current, wound) => current + wound.Comp2.BleedingAmount);

            if (bleedingAmount > woundable.BleedsThreshold)
                continue;

            var bleedTreatment = woundable.BleedingTreatmentAbility / bleedWounds.Length;
            foreach (var wound in bleedWounds)
            {
                wound.Comp2.BleedingAmountRaw -= bleedTreatment;
            }

            if (bleedWounds.Any(wound => wound.Comp2.IsBleeding))
                continue;

            var woundsToHeal =
                GetWoundableWounds(ent, woundable)
                    .Where(wound => CanHealWound(wound, wound))
                    .Where(wound => wound.Comp.DamagedLastTime + wound.Comp.CanHealAfter < Timing.CurTime)
                    .ToArray();

            if (woundsToHeal.Length == 0)
                continue;

            var healAmount = -woundable.HealAbility / woundsToHeal.Length;

            Entity<WoundableComponent> owner = (ent, woundable);
            foreach (var x in woundsToHeal)
            {
                ApplyWoundSeverity(x,
                    ApplyHealingRateMultipliers((x,x), owner, healAmount, owner),
                    x);
            }
        }
    }

    #region Helpers, Wound Inducing

    [PublicAPI]
    public override bool TryInduceWounds(
        EntityUid uid,
        WoundSpecifier wounds,
        out List<Entity<WoundComponent>> woundsInduced,
        WoundableComponent? woundable = null)
    {
        woundsInduced = new List<Entity<WoundComponent>>();
        if (!WoundableQuery.Resolve(uid, ref woundable))
            return false;

        foreach (var woundToInduce in wounds.WoundDict)
        {
            if (!TryInduceWound(uid, woundToInduce.Key, woundToInduce.Value, out var woundInduced, woundable))
                return false;

            woundsInduced.Add(woundInduced.Value);
        }

        return true;
    }

    [PublicAPI]
    public override bool TryInduceWound(
        EntityUid uid,
        string woundId,
        FixedPoint2 severity,
        [NotNullWhen(true)] out Entity<WoundComponent>? woundInduced,
        WoundableComponent? woundable = null)
    {
        woundInduced = null;
        if (!WoundableQuery.Resolve(uid, ref woundable))
            return false;

        if (TryContinueWound(uid, woundId, severity, out woundInduced, woundable))
            return true;

        return TryCreateWound(
            uid,
            woundId,
            severity,
            out woundInduced,
            woundable: woundable);
    }

    [PublicAPI]
    public override bool TryCreateWound(
        EntityUid uid,
        string woundProtoId,
        FixedPoint2 severity,
        [NotNullWhen(true)] out Entity<WoundComponent>? woundCreated,
        DamageGroupPrototype? damageGroup = null,
        WoundableComponent? woundable = null)
    {
        woundCreated = null;
        if (!IsWoundPrototypeValid(woundProtoId))
            return false;

        if (!WoundableQuery.Resolve(uid, ref woundable))
            return false;

        var wound = Spawn(woundProtoId);

        damageGroup ??= (from @group in _prototype.EnumeratePrototypes<DamageGroupPrototype>()
            where @group.DamageTypes.Contains(woundProtoId)
            select @group).FirstOrDefault();

        if (AddWound(uid, wound, severity, damageGroup))
        {
            woundCreated = (wound, WoundQuery.Comp(wound));
        }
        else
        {
            // The wound failed some important checks, and we cannot let an invalid wound to be spawned!
            QueueDel(wound);
            return false;
        }

        return true;
    }

    [PublicAPI]
    public override bool TryContinueWound(
        EntityUid uid,
        EntProtoId<WoundComponent> id,
        FixedPoint2 severity,
        [NotNullWhen(true)] out Entity<WoundComponent>? woundContinued,
        WoundableComponent? woundable = null)
    {
        woundContinued = null;
        if (!IsWoundPrototypeValid(id))
            return false;

        if (!WoundableQuery.Resolve(uid, ref woundable))
            return false;

        var proto = _prototype.Index(id);
        foreach (var wound in GetWoundableWounds(uid, woundable))
        {
            if (proto.ID != wound.Comp.DamageType)
                continue;

            ApplyWoundSeverity(wound, severity, wound);
            woundContinued = wound;

            return true;
        }

        return false;
    }

    [PublicAPI]
    public override bool TryMakeScar(
        EntityUid wound,
        [NotNullWhen(true)] out Entity<WoundComponent>? scarWound,
        WoundComponent? woundComponent = null)
    {
        scarWound = null;
        if (!WoundQuery.Resolve(wound, ref woundComponent))
            return false;

        if (!Random.Prob(_woundScarChance))
            return false;

        if (woundComponent.ScarWound == null || woundComponent.IsScar)
            return false;

        if (!TryCreateWound(woundComponent.HoldingWoundable,
                woundComponent.ScarWound,
                0.01f,
                out var createdWound,
                woundComponent.DamageGroup))
            return false;

        scarWound = createdWound;
        return true;
    }

    [PublicAPI]
    public override void ApplyWoundSeverity(
        EntityUid uid,
        FixedPoint2 severity,
        WoundComponent? wound = null)
    {
        if (!WoundQuery.Resolve(uid, ref wound))
            return;

        // No reason to update the wound if the woundable it is stored in is about to be deleted.
        if (TerminatingOrDeleted(wound.HoldingWoundable) || !WoundableQuery.TryComp(wound.HoldingWoundable, out var holdingComp))
            return;

        var old = wound.WoundSeverityPoint;
        wound.WoundSeverityPoint = severity > 0
            ? FixedPoint2.Max(FixedPoint2.Zero, old + ApplySeverityModifiers(wound.HoldingWoundable, severity, holdingComp))
            : FixedPoint2.Max(FixedPoint2.Zero, old + severity);

        if (wound.WoundSeverityPoint == old)
            return;

        if (wound.WoundSeverityPoint > old)
            wound.DamagedLastTime = Timing.CurTime;

        Entity<WoundableComponent> holdingWoundable = (wound.HoldingWoundable, holdingComp);

        RaiseWoundEvents(uid, holdingWoundable, wound, old, holdingWoundable);
        CheckSeverityThresholds(uid, wound);

        UpdateWoundableIntegrity(holdingWoundable, holdingWoundable);
        CheckWoundableSeverityThresholds(holdingWoundable, holdingWoundable);
    }

    [PublicAPI]
    public override void SetWoundSeverity(
        EntityUid uid,
        FixedPoint2 severity,
        WoundComponent? wound = null)
    {
        if (!WoundQuery.Resolve(uid, ref wound))
            return;

        // No reason to update the wound if the woundable it is stored in is about to be deleted.
        if (TerminatingOrDeleted(wound.HoldingWoundable) || !WoundableQuery.TryComp(wound.HoldingWoundable, out var holdingComp))
            return;

        var old = wound.WoundSeverityPoint;
        wound.WoundSeverityPoint =
            FixedPoint2.Max(FixedPoint2.Zero, ApplySeverityModifiers(wound.HoldingWoundable, severity, holdingComp));

        if (wound.WoundSeverityPoint == old)
            return;

        if (wound.WoundSeverityPoint > old)
            wound.DamagedLastTime = Timing.CurTime;

        Entity<WoundableComponent> holdingWoundable = (wound.HoldingWoundable, holdingComp);

        RaiseWoundEvents(uid, holdingWoundable, wound, old, holdingWoundable);
        CheckSeverityThresholds(uid, wound);

        UpdateWoundableIntegrity(holdingWoundable, holdingWoundable);
        CheckWoundableSeverityThresholds(holdingWoundable, holdingWoundable);
    }

    #endregion

    #region Severity Multipliers

    [PublicAPI]
    public override bool TryAddWoundableSeverityMultiplier(
        EntityUid uid,
        EntityUid owner,
        FixedPoint2 change,
        string identifier,
        WoundableComponent? component = null)
    {
        if (!WoundableQuery.Resolve(uid, ref component) || component.Wounds == null)
            return false;

        if (!component.SeverityMultipliers.TryAdd(owner, new WoundableSeverityMultiplier(change, identifier)))
            return false;

        foreach (var wound in GetWoundableWounds(uid, component))
        {
            CheckSeverityThresholds(wound, wound);
        }

        UpdateWoundableIntegrity(uid, component);
        CheckWoundableSeverityThresholds(uid, component);

        return true;
    }

    [PublicAPI]
    public override bool TryRemoveWoundableSeverityMultiplier(
        EntityUid uid,
        string identifier,
        WoundableComponent? component = null)
    {
        if (!WoundableQuery.Resolve(uid, ref component) || component.Wounds == null)
            return false;

        foreach (var multiplier in
                 component.SeverityMultipliers.Where(multiplier => multiplier.Value.Identifier == identifier))
        {
            if (!component.SeverityMultipliers.Remove(multiplier.Key, out _))
                return false;

            foreach (var wound in component.Wounds.ContainedEntities)
            {
                CheckSeverityThresholds(wound);
            }

            UpdateWoundableIntegrity(uid, component);
            CheckWoundableSeverityThresholds(uid, component);

            return true;
        }

        return false;
    }

    [PublicAPI]
    public override bool TryChangeWoundableSeverityMultiplier(
        EntityUid uid,
        string identifier,
        FixedPoint2 change,
        WoundableComponent? component = null)
    {
        if (!WoundableQuery.Resolve(uid, ref component) || component.Wounds == null)
            return false;

        foreach (var multiplier in
                 component.SeverityMultipliers.Where(multiplier => multiplier.Value.Identifier == identifier).ToList())
        {
            component.SeverityMultipliers.Remove(multiplier.Key, out var value);

            value.Change = change;
            component.SeverityMultipliers.Add(multiplier.Key, value);

            foreach (var wound in component.Wounds.ContainedEntities)
            {
                CheckSeverityThresholds(wound);
            }

            UpdateWoundableIntegrity(uid, component);
            CheckWoundableSeverityThresholds(uid, component);

            return true;
        }

        return false;
    }

    [PublicAPI]
    public override bool TryAddHealingRateMultiplier(
        EntityUid owner,
        EntityUid woundable,
        string identifier,
        FixedPoint2 change,
        WoundableComponent? component = null)
    {
        return Resolve(woundable, ref component) && component.HealingMultipliers.TryAdd(owner, new WoundableHealingMultiplier(change, identifier));
    }

    [PublicAPI]
    public override bool TryRemoveHealingRateMultiplier(
        EntityUid owner,
        EntityUid woundable,
        WoundableComponent? component = null)
    {
        return Resolve(woundable, ref component) && component.HealingMultipliers.Remove(owner);
    }

    #endregion

    #region Detaching Woundables

    [PublicAPI]
    public override void DestroyWoundable(
        EntityUid parentWoundableEntity,
        EntityUid woundableEntity,
        WoundableComponent? woundableComp = null,
        WoundableComponent? parentWoundableComp = null)
    {
        var topLevel = _destroyWoundableDepth == 0;
        EntityUid chestBody = default;

        if (topLevel
            && Body.TryGetWoundableBodyPartInfo(woundableEntity, out var bodyUid, out var partType, out _)
            && partType == BodyPartType.Chest)
        {
            chestBody = bodyUid;
        }

        _destroyWoundableDepth++;
        try
        {
            DestroyWoundableCore(parentWoundableEntity, woundableEntity, woundableComp, parentWoundableComp);
        }
        finally
        {
            _destroyWoundableDepth--;
        }

        if (topLevel
            && chestBody != default
            && !TerminatingOrDeleted(chestBody)
            && Body.IsOrganlessBody(chestBody))
        {
            // A direct chest destruction has removed all of the patient's organs. The
            // detachable-organ scatter path skips zero-external chest cascades, so clean
            // up the organless shell once the complete destruction has finished.
            Body.CleanupGibbedBodyShell(chestBody);
        }
    }

    private void DestroyWoundableCore(
        EntityUid parentWoundableEntity,
        EntityUid woundableEntity,
        WoundableComponent? woundableComp = null,
        WoundableComponent? parentWoundableComp = null)
    {
        if (!WoundableQuery.Resolve(woundableEntity, ref woundableComp)
            || !TryResolveDestroyParent(parentWoundableEntity, ref parentWoundableComp, out parentWoundableEntity))
            return;

        if (!Body.TryGetWoundableBodyPartInfo(woundableEntity, out var bodyUid, out var partType, out var symmetry))
        {
            if (HasComp<BrainComponent>(woundableEntity))
            {
                _brainPreserve.TryPreserveBrain(woundableEntity, Transform(woundableEntity).Coordinates);
                return;
            }

            if (_burnWoundable.ShouldBurnToAsh(woundableEntity, woundableComp))
            {
                SpawnPartBurnEffects(woundableEntity);
                QueueDel(woundableEntity);
                return;
            }

            DropWoundableOrgans(woundableEntity, woundableComp);
            QueueDel(woundableEntity);

            return;
        }

        if (HasComp<BrainComponent>(woundableEntity))
        {
            _brainPreserve.TryPreserveBrain(woundableEntity, Transform(woundableEntity).Coordinates);
            return;
        }

        if (_burnWoundable.ShouldBurnToAsh(woundableEntity, woundableComp))
        {
            BurnWoundableToAsh(parentWoundableEntity, woundableEntity, woundableComp, parentWoundableComp);
            return;
        }

        // This woundable reached full loss from damage; the detached remainder is
        // ruined tissue, not a surgically amputated part suitable for reattachment.
        EnsureComp<DestroyedOrganComponent>(woundableEntity);

        // if wounds amount somehow changes it triggers an enumeration error. owch
        woundableComp.AllowWounds = false;
        woundableComp.WoundableSeverity = WoundableSeverity.Loss;
        DirtyFields(woundableEntity, woundableComp, null,
            nameof(WoundableComponent.AllowWounds),
            nameof(WoundableComponent.WoundableSeverity));

        if (TryComp<TargetingComponent>(bodyUid, out var targeting))
        {
            RefreshBodyTargetingStatus(bodyUid, targeting);
        }

        Audio.PlayPvs(woundableComp.WoundableDestroyedSound, bodyUid);

        if (IsWoundableRoot(woundableEntity, woundableComp))
        {
            DropWoundableOrgans(woundableEntity, woundableComp);
            DestroyWoundableChildren(woundableEntity, woundableComp, markChildrenDestroyed: true);

            if (TryComp<OrganComponent>(woundableEntity, out var rootOrgan))
                TryViolentlyRemoveOrgan(woundableEntity, rootOrgan);

            TryDeleteWoundableAfterDetach(woundableEntity);

            // start-backmen: surgery-gib-threshold
            if (EntityManager.System<BkmSurgeryDestructibleSystem>().ShouldFullBodyGib(bodyUid))
                Body.GibBody(bodyUid); // More blood for the Blood Gods!
            // end-backmen: surgery-gib-threshold
        }
        else
        {
            if (TryComp<InventoryComponent>(bodyUid, out var inventory) // Prevent error for non-humanoids
                && Body.GetBodyPartCount(bodyUid, partType) == 1
                && Body.TryGetPartSlotContainerName(partType, out var containerNames))
            {
                foreach (var containerName in containerNames)
                {
                    Inventory.DropSlotContents(bodyUid, containerName, inventory);
                }
            }

            if (partType is BodyPartType.Hand or BodyPartType.Arm)
            {
                // Prevent anomalous behaviour
                Hands.TryDrop(bodyUid, woundableEntity);
            }

            DropWoundableOrgans(woundableEntity, woundableComp);
            DestroyWoundableChildren(woundableEntity, woundableComp, markChildrenDestroyed: true);

            foreach (var wound in GetWoundableWounds(woundableEntity, woundableComp))
            {
                TransferWoundDamage(parentWoundableEntity, woundableEntity, wound, parentWoundableComp, wound);
            }

            if (TryInduceWound(parentWoundableEntity, BluntWoundId, 15f, out var woundEnt, parentWoundableComp))
            {
                Trauma.AddTrauma(
                    parentWoundableEntity,
                    (parentWoundableEntity, parentWoundableComp),
                    (woundEnt.Value.Owner, EnsureComp<TraumaInflicterComponent>(woundEnt.Value.Owner)),
                    TraumaType.Dismemberment,
                    15f);
            }

            // It got destroyed by the transferred wound damage :sob:
            if (TerminatingOrDeleted(parentWoundableEntity))
                return;

            foreach (var wound in
                     GetWoundableWoundsWithComp<BleedInflicterComponent>(parentWoundableEntity, parentWoundableComp))
            {
                // Bleeding :3
                wound.Comp2.ScalingLimit += 4;
            }

            if (TryComp<OrganComponent>(woundableEntity, out var organ))
                TryViolentlyRemoveOrgan(woundableEntity, organ);

            TryDeleteWoundableAfterDetach(woundableEntity);
        }
    }

    private bool TryGetDetachedBodyBundle(EntityUid entity, [NotNullWhen(true)] out EntityUid bundle)
    {
        bundle = default;

        if (!Containers.TryGetContainingContainer(entity, out var container)
            || !HasComp<BkmDetachedBodyComponent>(container.Owner))
            return false;

        bundle = container.Owner;
        return true;
    }

    private bool IsInDetachedBodyBundle(EntityUid entity)
    {
        return TryGetDetachedBodyBundle(entity, out _);
    }

    private void TryDeleteWoundableAfterDetach(EntityUid woundableEntity)
    {
        if (IsInDetachedBodyBundle(woundableEntity))
            return;

        QueueDel(woundableEntity);
    }

    private void TryViolentlyRemoveOrgan(EntityUid woundableEntity, OrganComponent organ)
    {
        if (HasComp<DetachableOrganComponent>(woundableEntity))
        {
            using var _ = EntityManager.System<DetachableOrganSystem>().EnterViolentDetach();
            Body.RemoveOrgan(woundableEntity, organ);
            return;
        }

        Body.RemoveOrgan(woundableEntity, organ);
    }

    private bool TryResolveDestroyParent(
        EntityUid parentWoundableEntity,
        [NotNullWhen(true)] ref WoundableComponent? parentWoundableComp,
        out EntityUid resolvedParent)
    {
        resolvedParent = parentWoundableEntity;
        parentWoundableComp = null;

        if (WoundableQuery.TryComp(parentWoundableEntity, out parentWoundableComp))
            return true;

        if (!TryComp<BodyComponent>(parentWoundableEntity, out _)
            || !Body.TryGetWoundableTargetByType(parentWoundableEntity, BodyPartType.Chest, null, out var chest)
            || !WoundableQuery.TryComp(chest, out parentWoundableComp))
            return false;

        resolvedParent = chest;
        return true;
    }

    [PublicAPI]
    public override void AmputateWoundable(
        EntityUid parentWoundableEntity,
        EntityUid woundableEntity,
        WoundableComponent? woundableComp = null,
        WoundableComponent? parentWoundableComp = null)
    {
        if (!WoundableQuery.Resolve(woundableEntity, ref woundableComp)
            || !WoundableQuery.Resolve(parentWoundableEntity, ref parentWoundableComp))
            return;

        if (!Body.TryGetWoundableBodyPartInfo(parentWoundableEntity, out var bodyUid, out _, out _))
            return;

        Audio.PlayPvs(woundableComp.WoundableDelimbedSound, bodyUid);

        foreach (var wound in GetWoundableWounds(woundableEntity, woundableComp))
        {
            TransferWoundDamage(parentWoundableEntity, woundableEntity, wound);
        }

        // It got destroyed by the transfered wound damage :sob:
        if (TerminatingOrDeleted(parentWoundableEntity))
            return;

        foreach (var wound in
                 GetWoundableWoundsWithComp<BleedInflicterComponent>(parentWoundableEntity, parentWoundableComp))
        {
            wound.Comp2.ScalingLimit += 4;
        }

        AmputateWoundableSafely(parentWoundableEntity, woundableEntity, woundableComp, parentWoundableComp);

        if (!TerminatingOrDeleted(woundableEntity))
        {
            // Detachable limbs are moved into a detached-body bundle at the patient's position by
            // DetachableOrganSystem. The bundle is the visible part, so it must receive the impulse;
            // throwing the organ now contained inside it does nothing (and would double-throw it).
            var thrownEntity = TryGetDetachedBodyBundle(woundableEntity, out var bundle)
                ? bundle
                : woundableEntity;
            Throwing.TryThrow(thrownEntity, Random.NextAngle().ToWorldVec() * 7f, Random.Next(8, 24));
        }

        DirtyFields(woundableEntity, woundableComp, null,
            nameof(WoundableComponent.WoundableSeverity),
            nameof(WoundableComponent.AllowWounds));
    }

    [PublicAPI]
    public override void AmputateWoundableSafely(
        EntityUid parentWoundableEntity,
        EntityUid woundableEntity,
        WoundableComponent? woundableComp = null,
        WoundableComponent? parentWoundableComp = null)
    {
        if (!WoundableQuery.Resolve(woundableEntity, ref woundableComp)
            || !WoundableQuery.Resolve(parentWoundableEntity, ref parentWoundableComp))
            return;

        if (!Body.TryGetWoundableBodyPartInfo(parentWoundableEntity, out var bodyUid, out var parentPartType, out _))
            return;

        if (!Body.TryGetWoundableBodyPartInfo(woundableEntity, out _, out var childPartType, out _))
            return;

        woundableComp.WoundableSeverity = WoundableSeverity.Loss;

        if (TryComp<TargetingComponent>(bodyUid, out var targeting))
        {
            RefreshBodyTargetingStatus(bodyUid, targeting);
        }

        if (TryComp<InventoryComponent>(bodyUid, out var inventory)
            && Body.GetBodyPartCount(bodyUid, parentPartType) == 1
            && Body.TryGetPartSlotContainerName(childPartType, out var containerNames))
        {
            foreach (var containerName in containerNames)
            {
                Inventory.DropSlotContents(bodyUid, containerName, inventory);
            }
        }

        if (childPartType is BodyPartType.Hand or BodyPartType.Arm)
        {
            // Prevent anomalous behaviour
            Hands.TryDrop(bodyUid, woundableEntity);
        }

        // Still does the funny popping, if the children are critted. for the funny :3
        DestroyWoundableChildren(woundableEntity, woundableComp);

        DirtyField(woundableEntity, woundableComp, nameof(WoundableComponent.WoundableSeverity));

        if (TryComp<OrganComponent>(woundableEntity, out var organ) && organ.Body == bodyUid)
        {
            Body.RemoveOrgan(woundableEntity, organ);
            return;
        }
    }

    #endregion

    #region Wound Healing

    [PublicAPI]
    public override void ForceHealWoundsOnWoundable(EntityUid woundable,
        out FixedPoint2 healed,
        DamageGroupPrototype? damageGroup = null,
        WoundableComponent? component = null)
    {
        healed = 0;
        if (!Resolve(woundable, ref component))
            return;

        var woundsToHeal =
            GetWoundableWounds(woundable, component)
                .Where(wound => damageGroup == null || wound.Comp.DamageGroup == damageGroup)
                .ToList();

        foreach (var wound in woundsToHeal)
        {
            healed += wound.Comp.WoundSeverityPoint;
            RemoveWound(wound, wound);
        }

        UpdateWoundableIntegrity(woundable, component);
        CheckWoundableSeverityThresholds(woundable, component);
    }

    [PublicAPI]
    public override bool TryHealWoundsOnWoundable(EntityUid woundable,
        FixedPoint2 healAmount,
        string damageType,
        out FixedPoint2 healed,
        WoundableComponent? component = null,
        bool ignoreMultipliers = false)
    {
        healed = 0;
        if (!Resolve(woundable, ref component) || component.Wounds == null)
            return false;

        var woundsToHeal =
            (from wound in component.Wounds.ContainedEntities
                let woundComp = Comp<WoundComponent>(wound)
                where CanHealWound(wound)
                where damageType == woundComp.DamageType
                select (wound, woundComp)).Select(dummy => (Entity<WoundComponent>) dummy)
            .ToList();

        if (woundsToHeal.Count == 0)
            return false;

        var healNumba = healAmount / woundsToHeal.Count;
        var actualHeal = FixedPoint2.Zero;
        foreach (var wound in woundsToHeal)
        {
            var heal = ignoreMultipliers
                ? ApplyHealingRateMultipliers((wound,wound), woundable, -healNumba, component)
                : -healNumba;

            actualHeal += -heal;
            ApplyWoundSeverity(wound, heal, wound);
        }

        UpdateWoundableIntegrity(woundable, component);
        CheckWoundableSeverityThresholds(woundable, component);

        healed = actualHeal;
        return actualHeal > 0;
    }

    [PublicAPI]
    public override bool TryHealWoundsOnWoundable(EntityUid woundable,
        FixedPoint2 healAmount,
        out FixedPoint2 healed,
        WoundableComponent? component = null,
        DamageGroupPrototype? damageGroup = null,
        bool ignoreMultipliers = false)
    {
        healed = 0;
        if (!Resolve(woundable, ref component) || component.Wounds == null)
            return false;

        var woundsToHeal =
            (from wound in component.Wounds.ContainedEntities
                let woundComp = Comp<WoundComponent>(wound)
                where CanHealWound(wound)
                where damageGroup == null || damageGroup == woundComp.DamageGroup
                select (wound, woundComp)).Select(dummy => (Entity<WoundComponent>) dummy)
            .ToList(); // that's what I call LINQ.

        if (woundsToHeal.Count == 0)
            return false;

        var healNumba = healAmount / woundsToHeal.Count;
        var actualHeal = FixedPoint2.Zero;
        foreach (var wound in woundsToHeal)
        {
            var heal = ignoreMultipliers
                ? ApplyHealingRateMultipliers((wound,wound), woundable, -healNumba, component)
                : -healNumba;

            actualHeal += -heal;
            ApplyWoundSeverity(wound, heal, wound);
        }

        UpdateWoundableIntegrity(woundable, component);
        CheckWoundableSeverityThresholds(woundable, component);

        healed = actualHeal;
        return actualHeal > 0;
    }

    #endregion

    #region Private API

    private bool AddWound(
        EntityUid target,
        EntityUid wound,
        FixedPoint2 woundSeverity,
        DamageGroupPrototype? damageGroup,
        WoundableComponent? woundableComponent = null,
        WoundComponent? woundComponent = null)
    {
        if (!WoundableQuery.Resolve(target, ref woundableComponent, false)
            || !WoundQuery.Resolve(wound, ref woundComponent, false)
            || woundableComponent.Wounds == null
            || woundableComponent.Wounds.Contains(wound))
            return false;

        if (!woundableComponent.AllowWounds)
            return false;

        if (woundSeverity <= WoundThresholds[WoundSeverity.Healed])
            return false;

        Xform.SetParent(wound, target);
        woundComponent.HoldingWoundable = target;
        SetWoundDamageGroup(woundComponent, damageGroup);

        if (!Containers.Insert(wound, woundableComponent.Wounds))
            return false;

        SetWoundSeverity(wound, woundSeverity, woundComponent);

        var woundMeta = MetaData(wound);
        var targetMeta = MetaData(target);

        Log.Debug($"Wound: {woundMeta.EntityPrototype!.ID}({wound}) created on {targetMeta.EntityPrototype!.ID}({target})");

        DirtyFields(wound, woundComponent, null,
            nameof(WoundComponent.HoldingWoundable),
            nameof(WoundComponent.NetworkedDamageGroup),
            nameof(WoundComponent.WoundSeverityPoint),
            nameof(WoundComponent.WoundSeverity));
        SyncWoundDamageGroup(woundComponent);

        return true;
    }

    protected override bool RemoveWound(EntityUid woundEntity, WoundComponent? wound = null)
    {
        if (!WoundQuery.Resolve(woundEntity, ref wound, false)
            || !WoundableQuery.TryComp(wound.HoldingWoundable, out var woundable)
            || woundable.Wounds == null
            || !woundable.Wounds.Contains(woundEntity))
            return false;

        Log.Debug($"Wound: {MetaData(woundEntity).EntityPrototype!.ID}({woundEntity}) removed on {MetaData(wound.HoldingWoundable).EntityPrototype!.ID}({wound.HoldingWoundable})");

        // Remove trauma entities properly so bone/organ pain can resync instead of orphaning modifiers.
        if (TryComp<TraumaInflicterComponent>(woundEntity, out var traumaInflicter))
        {
            foreach (var traumaUid in traumaInflicter.TraumaContainer.ContainedEntities.ToList())
            {
                if (TryComp<TraumaComponent>(traumaUid, out var traumaComp))
                    Trauma.RemoveTrauma((traumaUid, traumaComp), (woundEntity, traumaInflicter));
            }
        }

        var woundableEnt = wound.HoldingWoundable;
        UpdateWoundableIntegrity(wound.HoldingWoundable, woundable);
        CheckWoundableSeverityThresholds(wound.HoldingWoundable, woundable);

        var woundChangedEvent = new WoundChangedEvent(
            wound,
            -wound.WoundSeverityPoint);
        RaiseLocalEvent(woundEntity, ref woundChangedEvent);

        var damageSpec = new DamageSpecifier();
        damageSpec.DamageDict.Add(wound.DamageType, -wound.WoundSeverityPoint);

        GetWoundsChanged(woundableEnt, woundableEnt, damageSpec, false, woundable);

        Containers.Remove(woundEntity, woundable.Wounds!, false, true);
        _pain.RefreshWoundablePain(woundableEnt, woundable); // backmen: phantom-pain-fix
        return true;
    }

    private void TransferWoundDamage(
        EntityUid parent,
        EntityUid severed,
        EntityUid wound,
        WoundableComponent? parentWoundableComp = null,
        WoundComponent? woundComp = null)
    {
        if (!WoundableQuery.Resolve(parent, ref parentWoundableComp, false)
            || !WoundQuery.Resolve(wound, ref woundComp, false))
            return;

        TryInduceWound(
            parent,
            woundComp.DamageType,
            woundComp.WoundSeverityPoint * _woundTransferPart,
            out _,
            parentWoundableComp);

        if (!Body.TryGetWoundableBodyPartInfo(severed, out _, out var severedPartType, out var severedSymmetry))
            return;

        foreach (var woundEnt in GetWoundableWounds(parent, parentWoundableComp))
        {
            if (woundEnt.Comp.DamageType != woundComp.DamageType)
                continue;

            var tourniquetable = EnsureComp<TourniquetableComponent>(woundEnt);
            tourniquetable.SeveredSymmetry = severedSymmetry ?? BodyPartSymmetry.None;
            tourniquetable.SeveredPartType = severedPartType;
        }
    }

    #endregion
}
