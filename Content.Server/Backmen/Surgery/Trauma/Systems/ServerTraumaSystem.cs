using System.Linq;
using Content.Server.Body.Systems;
using Content.Shared.Backmen.Body;
using Content.Shared.Backmen.Body.OrganRelations;
using Content.Shared.Backmen.Circulation;
using Content.Shared.Backmen.Surgery.Pain;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Backmen.Surgery.Traumas.Components;
using Content.Shared.Backmen.Surgery.Traumas.Systems;
using Content.Shared.Backmen.Surgery.Wounds;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Body;
using Content.Shared.FixedPoint;
using Content.Shared.Zombies;
using JetBrains.Annotations;
using Robust.Shared.Utility;

namespace Content.Server.Backmen.Surgery.Trauma.Systems;

public sealed partial class ServerTraumaSystem : TraumaSystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;

    /// <summary>
    /// Internal organs absorb only part of a penetrating wound's severity. Previously the full
    /// wound delta was written to a 15 HP organ, so any qualifying trauma roll destroyed it instantly.
    /// </summary>
    private const float OrganDamageSeverityScale = 0.5f;

    /// <summary>
    /// Relative likelihood of selecting an organ once an OrganDamage roll succeeds.
    /// Falls back to 1 for species-specific organs not listed here.
    /// </summary>
    private static readonly Dictionary<string, float> OrganHitWeights = new()
    {
        ["Brain"] = 0.40f,
        ["Eyes"] = 0.20f,
        ["Ears"] = 0.25f,
        ["Tongue"] = 0.15f,
        ["Heart"] = 0.20f,
        ["Lungs"] = 0.20f,
        ["Liver"] = 0.20f,
        ["Stomach"] = 0.15f,
        ["Kidneys"] = 0.15f,
        ["Appendix"] = 0.10f,
    };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TraumaInflicterComponent, WoundChangedEvent>(OnTraumaChanged);
        SubscribeLocalEvent<TraumaInflicterComponent, WoundHealAttemptEvent>(OnWoundHealAttempt);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var q = EntityQueryEnumerator<BoneComponent, MetaDataComponent>();
        while (q.MoveNext(out var uid, out var bone, out var meta))
        {
            if (Paused(uid, meta))
                continue;

            // Deleted or for some reason, or out of the woundable.
            if (!bone.BoneWoundable.HasValue || !WoundableQuery.TryComp(bone.BoneWoundable, out var woundable))
                continue;

            if (!Body.TryGetWoundableBodyPartInfo(bone.BoneWoundable.Value, out var bodyUid, out _, out _))
                continue;

            if (woundable.WoundableSeverity is WoundableSeverity.Critical or WoundableSeverity.Loss)
                continue;

            // Broken bones need surgical treatment; Damaged bones heal passively.
            if (bone.BoneSeverity is BoneSeverity.Broken)
                continue;

            if (bone.BoneIntegrity >= bone.IntegrityCap)
                continue;

            if (MobState.IsDead(bodyUid))
                continue;

            // Regeneration rates are authored per second; accumulate frame time so
            // sub-hundredth per-tick amounts do not vanish in FixedPoint2 truncation.
            bone.RegenerationAccumulated += frameTime;
            if (bone.RegenerationAccumulated < 1f)
                continue;

            var boneRegenerationTime = bone.RegenerationAccumulated;
            bone.RegenerationAccumulated = 0f;
            ApplyDamageToBone(uid, -(bone.BoneRegenerationRate * boneRegenerationTime), bone);
        }

        // Organ regeneration
        var organQuery = EntityQueryEnumerator<OrganComponent, MetaDataComponent>();
        while (organQuery.MoveNext(out var uid, out var organ, out var meta))
        {
            if (Paused(uid, meta))
                continue;

            if (organ.Body == null)
                continue;

            if (MobState.IsDead(organ.Body.Value))
                continue;

            // Get the external woundable hosting this organ. Internal organs live directly
            // in BodyComponent.Organs, so the legacy BodyPartComponent lookup is not usable.
            if (!TryGetOrganHostWoundable(uid, out var host)
                || !WoundableQuery.TryComp(host, out var woundable))
                continue;

            if (woundable.WoundableSeverity is WoundableSeverity.Critical or WoundableSeverity.Loss)
                continue;

            // Skip if organ is already at full integrity
            if (organ.OrganIntegrity >= organ.IntegrityCap)
                continue;

            // Regenerate by reducing damage modifiers
            if (organ.IntegrityModifiers.Count == 0)
                continue;

            // Regeneration rates are authored per second; accumulate frame time so
            // sub-hundredth per-tick amounts do not vanish in FixedPoint2 truncation.
            organ.RegenerationAccumulated += frameTime;
            if (organ.RegenerationAccumulated < 1f)
                continue;

            var organRegenerationTime = organ.RegenerationAccumulated;
            organ.RegenerationAccumulated = 0f;
            var regenerationAmount = organ.OrganRegenerationRate * organRegenerationTime;
            var modifiersToProcess = organ.IntegrityModifiers.ToList();

            foreach (var modifier in modifiersToProcess)
            {
                if (modifier.Value <= 0)
                    continue;

                if (regenerationAmount <= 0)
                    break;

                var reduction = FixedPoint2.Min(regenerationAmount, modifier.Value);
                if (reduction <= 0)
                    continue;

                // Use TryChangeOrganDamageModifier to properly reduce the modifier
                // Negative change means healing
                if (TryChangeOrganDamageModifier(uid, -reduction, modifier.Key.Item2, modifier.Key.Item1, organ))
                {
                    regenerationAmount -= reduction;

                    // Check if modifier reached zero or below and remove it
                    if (organ.IntegrityModifiers.TryGetValue(modifier.Key, out var newValue) && newValue <= 0)
                    {
                        TryRemoveOrganDamageModifier(uid, modifier.Key.Item2, modifier.Key.Item1, organ);
                    }
                }
            }
        }
    }

    #region Very Private Server API

    private void OnTraumaChanged(
        Entity<TraumaInflicterComponent> wound,
        ref WoundChangedEvent args)
    {
        if (args.Delta <= 0)
            return;

        var threshold = wound.Comp.SeverityThreshold;
        if (args.Delta < threshold)
        {
            // SeverityThreshold describes the wound, not the size of a single hit.
            // Small rounds (e.g. 9x17 pistol rounds) must be able to accumulate into an organ-trauma roll.
            var newSeverity = args.Component.WoundSeverityPoint;
            var oldSeverity = newSeverity - args.Delta;
            if ((int)(newSeverity / threshold) == (int)(oldSeverity / threshold))
                return;

            var smallHitWoundable = args.Component.HoldingWoundable;
            var smallHitWoundableComp = Comp<WoundableComponent>(smallHitWoundable);
            var smallHitTraumas = new List<TraumaType>();

            if (wound.Comp.AllowedTraumas.Contains(TraumaType.OrganDamage)
                && RandomOrganTraumaChance((smallHitWoundable, smallHitWoundableComp), wound))
                smallHitTraumas.Add(TraumaType.OrganDamage);

            if (wound.Comp.AllowedTraumas.Contains(TraumaType.VeinsDamage)
                && RandomVeinsTraumaChance((smallHitWoundable, smallHitWoundableComp), wound))
                smallHitTraumas.Add(TraumaType.VeinsDamage);

            if (smallHitTraumas.Count == 0)
                return;

            ApplyTraumas((smallHitWoundable, smallHitWoundableComp), wound, smallHitTraumas, args.Delta);
            return;
        }

        var traumasToInduce = RandomTraumaChance(args.Component.HoldingWoundable, wound, args.Delta);
        if (traumasToInduce.Count <= 0)
            return;

        var woundable = args.Component.HoldingWoundable;
        var woundableComp = Comp<WoundableComponent>(args.Component.HoldingWoundable);
        ApplyTraumas((woundable, woundableComp), wound, traumasToInduce, args.Delta);
    }

    private void OnWoundHealAttempt(
        Entity<TraumaInflicterComponent> inflicter,
        ref WoundHealAttemptEvent args)
    {
        var parentWoundable = args.Woundable;
        if (AnyTraumasBlockingHealing(parentWoundable, parentWoundable))
            args.Cancelled = true;
    }

    private void ApplyTraumas(Entity<WoundableComponent> target, Entity<TraumaInflicterComponent> inflicter, List<TraumaType> traumas, FixedPoint2 severity)
    {
        if (!Body.TryGetWoundableBodyPartInfo(target, out var bodyUid, out _, out _))
            return;

        foreach (var trauma in traumas)
        {
            // Zombies lose limbs neither from random trauma nor from overkill.
            if (trauma == TraumaType.Dismemberment && HasComp<ZombieComponent>(bodyUid))
                continue;

            var appliedSeverity = trauma == TraumaType.OrganDamage
                ? severity * FixedPoint2.New(OrganDamageSeverityScale)
                : severity;

            EntityUid? targetChosen = null;
            switch (trauma)
            {
                case TraumaType.BoneDamage:
                    targetChosen = target.Comp.Bone.ContainedEntities.FirstOrNull();
                    break;

                case TraumaType.OrganDamage:
                    targetChosen = PickOrganForTrauma(target);

                    break;
                case TraumaType.Dismemberment:
                    targetChosen = target.Comp.ParentWoundable;
                    break;

                case TraumaType.NerveDamage:
                    targetChosen = target;
                    break;

                case TraumaType.VeinsDamage:
                    targetChosen = target.Owner;
                    break;
            }

            if (targetChosen == null)
                continue;

            var beforeTraumaInduced = new BeforeTraumaInducedEvent(appliedSeverity, targetChosen.Value, trauma);
            RaiseLocalEvent(target, ref beforeTraumaInduced);

            if (beforeTraumaInduced.Cancelled)
                continue;

            switch (trauma)
            {
                case TraumaType.BoneDamage:
                    // Pain is synced from bone integrity in OnBoneIntegrityChanged / SyncBoneDamagePain.
                    ApplyBoneTrauma(targetChosen.Value, target, inflicter, severity);
                    break;

                case TraumaType.OrganDamage:
                    var traumaEnt = AddTrauma(targetChosen.Value, target, inflicter, TraumaType.OrganDamage, appliedSeverity);
                    if (!TryChangeOrganDamageModifier(targetChosen.Value, appliedSeverity, traumaEnt, "WoundableDamage"))
                    {
                        TryAddOrganDamageModifier(targetChosen.Value, appliedSeverity, traumaEnt, "WoundableDamage");
                    }

                    break;

                case TraumaType.NerveDamage:
                    if (!Consciousness.TryGetNerveSystem(bodyUid, out var nerveSysN))
                        break;

                    var time = TimeSpan.FromSeconds((float) severity * 2.4);

                    // Fooling people into thinking they have no pain.
                    // 10 (raw pain) * 1.4 (multiplier) = 14 (actual pain)
                    // 1 - 0.28 = 0.72 (the fraction of pain the person feels)
                    // 14 * 0.72 = 10.08 (the pain the player can actually see) ... Barely noticeable :3
                    Pain.TryAddPainMultiplier(nerveSysN.Value,
                        "NerveDamage",
                        1.4f,
                        time: time);

                    Pain.TryAddPainFeelsModifier(nerveSysN.Value,
                        "NerveDamage",
                        target,
                        -0.28f,
                        time: time);

                    foreach (var child in Wound.GetAllWoundableChildren(target))
                    {
                        // Funner! Very unlucky of you if your chest gets hit. Rest in pieces
                        Pain.TryAddPainFeelsModifier(nerveSysN.Value,
                            "NerveDamage",
                            child,
                            -0.7f,
                            time: time);
                    }

                    break;

                case TraumaType.Dismemberment:
                    if (!Wound.IsWoundableRoot(target)
                        && Wound.TryInduceWound(targetChosen.Value, "Blunt", 10f, out var woundInduced))
                    {
                        AddTrauma(
                            targetChosen.Value,
                                (targetChosen.Value, Comp<WoundableComponent>(targetChosen.Value)),
                            (woundInduced.Value.Owner, EnsureComp<TraumaInflicterComponent>(woundInduced.Value.Owner)),
                            TraumaType.Dismemberment,
                            severity);

                        if (!HasComp<BrainComponent>(target))
                            EnsureComp<DestroyedOrganComponent>(target);
                        Wound.AmputateWoundable(targetChosen.Value, target, target);
                    }

                    break;

                case TraumaType.VeinsDamage:
                    if (!TryComp<BleedInflicterComponent>(inflicter, out var vesselBleeds))
                        break;

                    // Reuse the existing vessel type when the same wound is hit
                    // again, otherwise roll whether this is an artery or a vein.
                    var vesselKind = vesselBleeds.VesselKind;
                    if (vesselKind == BloodVesselKind.None)
                        vesselKind = RollVesselKind();

                    var vesselTrauma = AddTrauma(
                        targetChosen.Value,
                        target,
                        inflicter,
                        TraumaType.VeinsDamage,
                        severity);
                    var vesselTraumaComp = EnsureComp<BloodVesselTraumaComponent>(vesselTrauma);
                    vesselTraumaComp.Kind = vesselKind;
                    Dirty(vesselTrauma, vesselTraumaComp);

                    if (vesselBleeds.VesselKind == BloodVesselKind.None)
                        _bloodstream.ApplyBloodVesselTrauma(inflicter.Owner, vesselKind);

                    break;
            }

            Log.Debug($"A new trauma (Raw Severity: {severity}, Applied: {appliedSeverity}) was created on target: {target}. Type: {trauma}.");
        }
    }

    private EntityUid? PickOrganForTrauma(EntityUid woundable)
    {
        // Detached-bundle brains get protection before a large hit rolls trauma, so keep them
        // out of the organ-trauma pool until the bundle can eject them intact.
        var organs = Body.GetOrgansForWoundable(woundable)
            .Where(organ => organ.Component.OrganSeverity != OrganSeverity.Destroyed
                && !HasComp<BkmDetachedBrainProtectionComponent>(organ.Id))
            .ToList();
        if (organs.Count == 0)
            return null;

        var totalWeight = 0f;
        Span<float> weights = stackalloc float[organs.Count];
        for (var i = 0; i < organs.Count; i++)
        {
            var category = organs[i].Component.Category;
            var weight = category != null && OrganHitWeights.TryGetValue(category.Value.Id, out var configured)
                ? configured
                : 1f;
            weights[i] = weight;
            totalWeight += weight;
        }

        var roll = Random.NextFloat() * totalWeight;
        for (var i = 0; i < organs.Count; i++)
        {
            roll -= weights[i];
            if (roll <= 0f)
                return organs[i].Id;
        }

        return organs[^1].Id;
    }

    #endregion

    #region Public API

    [PublicAPI]
    public bool TryApplyTraumas(
        Entity<WoundableComponent> target,
        Entity<TraumaInflicterComponent> inflicter,
        IReadOnlyList<TraumaType> traumas,
        FixedPoint2 severity)
    {
        if (traumas.Count == 0)
            return false;

        ApplyTraumas(target, inflicter, traumas.ToList(), severity);
        return true;
    }

    [PublicAPI]
    public override EntityUid AddTrauma(
        EntityUid target,
        Entity<WoundableComponent> holdingWoundable,
        Entity<TraumaInflicterComponent> inflicter,
        TraumaType traumaType,
        FixedPoint2 severity)
    {
        foreach (var trauma in inflicter.Comp.TraumaContainer.ContainedEntities)
        {
            var containedTraumaComp = Comp<TraumaComponent>(trauma);
            if (containedTraumaComp.TraumaType != traumaType || containedTraumaComp.TraumaTarget != target)
                continue;
            // Check for TraumaTarget isn't really necessary..
            // Right now wounds on a specified woundable can't wound other woundables, but in case IF something happens or IF someone decides to do that

            containedTraumaComp.TraumaSeverity = severity;
            return trauma;
        }

        var traumaEnt = Spawn(inflicter.Comp.TraumaPrototypes[traumaType]);
        var traumaComp = EnsureComp<TraumaComponent>(traumaEnt);

        traumaComp.TraumaSeverity = severity;

        traumaComp.TraumaTarget = target;
        traumaComp.HoldingWoundable = holdingWoundable;

        Container.Insert(traumaEnt, inflicter.Comp.TraumaContainer);

        // Raise the event on the woundable
        var ev = new TraumaInducedEvent((traumaEnt, traumaComp), target, severity, traumaType);
        RaiseLocalEvent(holdingWoundable, ref ev);

        // Raise the event on the inflicter (wound)
        var ev1 = new TraumaInducedEvent((traumaEnt, traumaComp), target, severity, traumaType);
        RaiseLocalEvent(inflicter, ref ev1);

        DirtyFields(traumaEnt, traumaComp, null,
            nameof(TraumaComponent.TraumaSeverity),
            nameof(TraumaComponent.TraumaTarget),
            nameof(TraumaComponent.HoldingWoundable),
            nameof(TraumaComponent.TraumaType));
        return traumaEnt;
    }

    [PublicAPI]
    public override void RemoveTrauma(
        Entity<TraumaComponent> trauma,
        Entity<TraumaInflicterComponent> inflicterWound)
    {
        Container.Remove(trauma.Owner, inflicterWound.Comp.TraumaContainer, reparent: false, force: true);

        if (trauma.Comp.TraumaTarget != null)
        {
            var ev = new TraumaBeingRemovedEvent(trauma, trauma.Comp.TraumaTarget.Value, trauma.Comp.TraumaSeverity, trauma.Comp.TraumaType);
            RaiseLocalEvent(inflicterWound, ref ev);

            if (trauma.Comp.HoldingWoundable != null)
            {
                var ev1 = new TraumaBeingRemovedEvent(trauma, trauma.Comp.TraumaTarget.Value, trauma.Comp.TraumaSeverity, trauma.Comp.TraumaType);
                RaiseLocalEvent(trauma.Comp.HoldingWoundable.Value, ref ev1);
            }

            if (trauma.Comp.TraumaType == TraumaType.BoneDamage && trauma.Comp.HoldingWoundable is { } holdingWoundable)
                TryClearBoneDamagePain(holdingWoundable); // syncs remaining bone pain, or clears if healed
        }

        QueueDel(trauma);
    }

    [PublicAPI]
    public override void RemoveTrauma(Entity<TraumaComponent> trauma)
    {
        if (!Container.TryGetContainingContainer((trauma.Owner, Transform(trauma.Owner), MetaData(trauma.Owner)), out var traumaContainer))
            return;

        if (!TryComp<TraumaInflicterComponent>(traumaContainer.Owner, out var traumaInflicter))
            return;

        RemoveTrauma(trauma, (traumaContainer.Owner, traumaInflicter));
    }

    #endregion

    #region Organs

    private void UpdateOrganIntegrity(EntityUid uid, OrganComponent organ)
    {
        var oldIntegrity = organ.OrganIntegrity;
        var damage = organ.IntegrityModifiers
            .Aggregate(FixedPoint2.Zero, (current, modifier) => current + modifier.Value);
        organ.OrganIntegrity = FixedPoint2.Clamp(organ.IntegrityCap - damage, 0, organ.IntegrityCap);

        if (oldIntegrity != organ.OrganIntegrity)
        {
            var ev = new OrganIntegrityChangedEvent(oldIntegrity, organ.OrganIntegrity);
            RaiseLocalEvent(uid, ref ev);

            if (TryGetOrganHostWoundable(uid, out var host))
            {
                var ev1 = new OrganIntegrityChangedEventOnWoundable((uid, organ), oldIntegrity, organ.OrganIntegrity);
                RaiseLocalEvent(host, ref ev1);
            }
        }

        var nearestSeverity = organ.OrganSeverity;
        foreach (var (severity, value) in organ.IntegrityThresholds.OrderByDescending(kv => kv.Value))
        {
            if (organ.OrganIntegrity < value)
                continue;

            nearestSeverity = severity;
            break;
        }

        if (nearestSeverity != organ.OrganSeverity)
        {
            var old = organ.OrganSeverity;
            organ.OrganSeverity = nearestSeverity;
            Dirty(uid, organ);

            var ev = new OrganDamageSeverityChanged(old, nearestSeverity);
            RaiseLocalEvent(uid, ref ev);

            if (TryGetOrganHostWoundable(uid, out var host))
            {
                var ev1 = new OrganDamageSeverityChangedOnWoundable((uid, organ), old, nearestSeverity);
                RaiseLocalEvent(host, ref ev1);
            }
        }
    }

    [PublicAPI]
    public override bool TryRemoveOrganDamageModifier(
        EntityUid uid,
        EntityUid effectOwner,
        string identifier,
        OrganComponent? organ = null)
    {
        if (!OrganQuery.Resolve(uid, ref organ))
            return false;

        if (!organ.IntegrityModifiers.Remove((identifier, effectOwner)))
            return false;

        if (TryComp<TraumaComponent>(effectOwner, out var traumaComp))
        {
            RemoveTrauma((effectOwner, traumaComp));
        }

        UpdateOrganIntegrity(uid, organ);
        return true;
    }

    [PublicAPI]
    public override bool TryChangeOrganDamageModifier(
        EntityUid uid,
        FixedPoint2 change,
        EntityUid effectOwner,
        string identifier,
        OrganComponent? organ = null)
    {
        if (change == 0)
            return false;

        if (!OrganQuery.Resolve(uid, ref organ))
            return false;

        if (!organ.IntegrityModifiers.TryGetValue((identifier, effectOwner), out var value))
            return false;

        organ.IntegrityModifiers[(identifier, effectOwner)] = value + change;
        UpdateOrganIntegrity(uid, organ);

        return true;
    }

    [PublicAPI]
    public override bool TrySetOrganDamageModifier(
        EntityUid uid,
        FixedPoint2 severity,
        EntityUid effectOwner,
        string identifier,
        OrganComponent? organ = null)
    {
        if (severity == 0)
            return false;

        if (!OrganQuery.Resolve(uid, ref organ))
            return false;

        organ.IntegrityModifiers[(identifier, effectOwner)] = severity;
        UpdateOrganIntegrity(uid, organ);

        return true;
    }

    public override bool TryAddOrganDamageModifier(
        EntityUid uid,
        FixedPoint2 severity,
        EntityUid effectOwner,
        string identifier,
        OrganComponent? organ = null)
    {
        if (severity == 0)
            return false;

        if (!OrganQuery.Resolve(uid, ref organ))
            return false;

        if (!organ.IntegrityModifiers.TryAdd((identifier, effectOwner), severity))
            return false;
        UpdateOrganIntegrity(uid, organ);

        return true;
    }

    /// <summary>
    /// Sets organ severity and raises <see cref="OrganDamageSeverityChanged"/>.
    /// </summary>
    [PublicAPI]
    public void SetOrganSeverity(EntityUid uid, OrganSeverity severity, OrganComponent? organ = null)
    {
        if (!OrganQuery.Resolve(uid, ref organ))
            return;

        var old = organ.OrganSeverity;
        if (old == severity)
            return;

        organ.OrganSeverity = severity;
        Dirty(uid, organ);

        var ev = new OrganDamageSeverityChanged(old, severity);
        RaiseLocalEvent(uid, ref ev);

        if (TryGetOrganHostWoundable(uid, out var host))
        {
            var ev1 = new OrganDamageSeverityChangedOnWoundable((uid, organ), old, severity);
            RaiseLocalEvent(host, ref ev1);
        }
    }

    /// <summary>
    /// Internal organs live in the body's organ container, not inside their host external organ.
    /// Woundable-scoped organ damage events must be raised on the external woundable that hosts the organ.
    /// </summary>
    private bool TryGetOrganHostWoundable(EntityUid organUid, out EntityUid host)
    {
        host = default;

        if (WoundableQuery.HasComponent(organUid))
        {
            host = organUid;
            return true;
        }

        if (!TryComp<OrganComponent>(organUid, out var organ) || organ.Body is not { } body)
            return false;

        foreach (var woundable in Body.GetWoundableTargets(body))
        {
            foreach (var (organId, _) in Body.GetOrgansForWoundable(woundable))
            {
                if (organId != organUid)
                    continue;

                host = woundable;
                return true;
            }
        }

        return false;
    }

    #endregion

    #region Bones

    private void CheckBoneSeverity(EntityUid bone, BoneComponent boneComp)
    {
        var nearestSeverity = boneComp.BoneSeverity;
        foreach (var (severity, value) in boneComp.BoneThresholds.OrderByDescending(kv => kv.Value))
        {
            if (boneComp.BoneIntegrity < value)
                continue;

            nearestSeverity = severity;
            break;
        }

        if (nearestSeverity != boneComp.BoneSeverity)
        {
            var ev = new BoneSeverityChangedEvent((bone, boneComp), boneComp.BoneSeverity, nearestSeverity);
            RaiseLocalEvent(bone, ref ev, true);
        }
        boneComp.BoneSeverity = nearestSeverity;

        DirtyField(bone, boneComp, nameof(BoneComponent.BoneSeverity));
    }



    [PublicAPI]
    public override bool ApplyBoneTrauma(
        EntityUid boneEnt,
        Entity<WoundableComponent> woundable,
        Entity<TraumaInflicterComponent> inflicter,
        FixedPoint2 inflicterSeverity,
        BoneComponent? boneComp = null)
    {
        if (!BoneQuery.Resolve(boneEnt, ref boneComp))
            return false;

        AddTrauma(boneEnt, woundable, inflicter, TraumaType.BoneDamage, inflicterSeverity);
        ApplyDamageToBone(boneEnt, inflicterSeverity, boneComp);
        // Integrity may be unchanged (already at 0) — still sync pain from current bone state.
        SyncBoneDamagePain(woundable, boneComp);

        return true;
    }

    [PublicAPI]
    public override bool SetBoneIntegrity(
        EntityUid bone,
        FixedPoint2 integrity,
        BoneComponent? boneComp = null)
    {
        if (!BoneQuery.Resolve(bone, ref boneComp))
            return false;

        var newIntegrity = FixedPoint2.Clamp(integrity, 0, boneComp.IntegrityCap);
        if (boneComp.BoneIntegrity == newIntegrity)
            return false;

        var ev = new BoneIntegrityChangedEvent((bone, boneComp), boneComp.BoneIntegrity, newIntegrity);
        RaiseLocalEvent(bone, ref ev);

        boneComp.BoneIntegrity = newIntegrity;
        CheckBoneSeverity(bone, boneComp);

        DirtyField(bone, boneComp, nameof(BoneComponent.BoneIntegrity));
        return true;
    }

    public override bool ApplyDamageToBone(
        EntityUid bone,
        FixedPoint2 severity,
        BoneComponent? boneComp = null)
    {
        if (severity == 0)
            return false;

        if (!BoneQuery.Resolve(bone, ref boneComp))
            return false;

        var newIntegrity = FixedPoint2.Clamp(boneComp.BoneIntegrity - severity, 0, boneComp.IntegrityCap);
        if (boneComp.BoneIntegrity == newIntegrity)
            return false;

        var ev = new BoneIntegrityChangedEvent((bone, boneComp), boneComp.BoneIntegrity, newIntegrity);
        RaiseLocalEvent(bone, ref ev);

        boneComp.BoneIntegrity = newIntegrity;
        CheckBoneSeverity(bone, boneComp);

        DirtyField(bone, boneComp, nameof(BoneComponent.BoneIntegrity));
        return true;
    }

    #endregion
}
