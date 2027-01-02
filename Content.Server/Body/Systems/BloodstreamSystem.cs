using Content.Server.Popups;
using System.Linq;
using Content.Shared.Backmen.CCVar;
using Content.Shared.Backmen.Circulation;
using Content.Shared.Backmen.Surgery.Consciousness.Components;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Backmen.Surgery.Traumas.Components;
using Content.Shared.Backmen.Surgery.Wounds;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Backmen.Surgery.Wounds.Systems;
using Content.Shared.Body; // backmen: cauterize-nubody
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Forensics;
using Content.Shared.FixedPoint;
using Content.Shared.Popups;
using JetBrains.Annotations;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.Body.Systems;

public sealed partial class BloodstreamSystem : SharedBloodstreamSystem
{
    // backmen edit start
    private static readonly HashSet<string> CauterizingDamageTypes = ["Heat", "Cold"];

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private WoundSystem _wound = default!;
    [Dependency] private PopupSystem _popupSystem = default!;
    [Dependency] private SharedAudioSystem _audio = default!;


    private float _bleedingSeverityTrade;
    private float _bleedsScalingTime;

    private EntityQuery<WoundableComponent> _woundableQuery;
    // backmen edit end

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BloodstreamComponent, GenerateDnaEvent>(OnDnaGenerated);

        // backmen edit start
        SubscribeLocalEvent<BleedInflicterComponent, WoundHealAttemptEvent>(OnWoundHealAttempt);
        SubscribeLocalEvent<BleedInflicterComponent, WoundChangedEvent>(OnWoundChanged);
        SubscribeLocalEvent<BleedInflicterComponent, TraumaBeingRemovedEvent>(OnVesselTraumaRemoved);
        SubscribeLocalEvent<WoundableComponent, WoundsChangedEvent>(OnWoundsChanged);

        Subs.CVar(_cfg, CCVars.BleedingSeverityTrade, value => _bleedingSeverityTrade = value, true);
        Subs.CVar(_cfg, CCVars.BleedsScalingTime, value => _bleedsScalingTime = value, true);

        BleedsQuery = GetEntityQuery<BleedInflicterComponent>();
        _woundableQuery = GetEntityQuery<WoundableComponent>();
        ConsciousnessQuery = GetEntityQuery<ConsciousnessComponent>();
        // backmen edit end
    }

    // forensics is not predicted yet
    private void OnDnaGenerated(Entity<BloodstreamComponent> entity, ref GenerateDnaEvent args)
    {
        if (SolutionContainer.ResolveSolution(entity.Owner, entity.Comp.BloodSolutionName, ref entity.Comp.BloodSolution, out var bloodSolution))
        {
            var data = NewEntityBloodData(entity);
            entity.Comp.BloodReferenceSolution.SetReagentData(data);

            foreach (var reagent in bloodSolution.Contents)
            {
                List<ReagentData> reagentData = reagent.Reagent.EnsureReagentData();
                reagentData.RemoveAll(x => x is DnaData);
                reagentData.AddRange(data);
            }
        }
        else
            Log.Error("Unable to set bloodstream DNA, solution entity could not be resolved");
    }

    // backmen edit start
    private void OnWoundHealAttempt(EntityUid uid, BleedInflicterComponent component, ref WoundHealAttemptEvent args)
    {
        if (component.IsBleeding || component.VesselKind != BloodVesselKind.None)
            args.Cancelled = true;
    }

    private void OnWoundsChanged(Entity<WoundableComponent> ent, ref WoundsChangedEvent args)
    {
        if (!args.DamageIncreased)
            return;

        var cauterizers = new HashSet<ProtoId<DamageTypePrototype>>();

        foreach (var wound in args.AddedWounds)
        {
            if (wound.Comp.WoundSeverityPoint > 0 && CauterizingDamageTypes.Contains(wound.Comp.DamageType))
                cauterizers.Add(wound.Comp.DamageType);
        }

        foreach (var (wound, delta) in args.ChangedWounds)
        {
            if (delta > 0 && CauterizingDamageTypes.Contains(wound.Comp.DamageType))
                cauterizers.Add(wound.Comp.DamageType);
        }

        if (cauterizers.Count == 0)
            return;

        TryCauterizeBleedingWounds(ent, cauterizers);
    }

    private void OnWoundChanged(EntityUid uid, BleedInflicterComponent component, ref WoundChangedEvent args)
    {
        // Deep vessel bleeding must survive tourniquets and must not fade out
        // over time. A tourniquet suppresses it through CanWoundBleed instead.
        if (component.VesselKind != BloodVesselKind.None)
        {
            if (args.Delta > 0)
            {
                var multiplier = BleedInflicterComponent.GetVesselBleedMultiplier(component.VesselKind);
                var newRaw = args.Component.WoundSeverityPoint * _bleedingSeverityTrade * multiplier;
                component.BleedingAmountRaw = FixedPoint2.Max(component.BleedingAmountRaw, newRaw);
            }

            component.Scaling = FixedPoint2.New(1);
            component.IsBleeding = true;
            Dirty(uid, component);
            return;
        }

        if (args.Component.WoundSeverityPoint < component.SeverityThreshold)
        {
            return;
        }
        else
        {
            if (!CanWoundBleed((uid, component))
                && component.BleedingAmount < component.BleedingAmountRaw * component.ScalingLimit / 2)
            {
                component.BleedingAmountRaw = 0;
                component.SeverityPenalty = 0;
                component.Scaling = 0;

                component.IsBleeding = false;
            }
            else
            {
                if (args.Delta < 0)
                    return;

                // TODO: Instant bloodloss isn't funny at all
                //var prob = Math.Clamp((float) args.Delta / 25, 0, 1);
                //if (args.Delta > 0 && _robustRandom.Prob(prob))
                //{
                //    var woundable = args.Component.HoldingWoundable;
                //    if (TryComp(woundable, out BodyPartComponent? bodyPart) && bodyPart.Body.HasValue)
                //    {
                //        var bodyEnt = bodyPart.Body.Value;
                //        var bloodstream = Comp<BloodstreamComponent>(bodyEnt);

                        // instant blood loss
                //        TryModifyBloodLevel(bodyEnt, (-args.Delta) / 15, bloodstream);
                //        _audio.PlayPvs(bloodstream.InstantBloodSound, bodyEnt);
                //    }
                //}

                var oldBleedsAmount = component.BleedingAmountRaw;
                component.BleedingAmountRaw = args.Component.WoundSeverityPoint * _bleedingSeverityTrade;

                var severityPenalty = component.BleedingAmountRaw - oldBleedsAmount / _bleedsScalingTime;
                component.SeverityPenalty += severityPenalty;

                if (component.IsBleeding)
                {
                    // Pump up the bleeding if hit again.
                    component.ScalingLimit += args.Delta * _bleedingSeverityTrade;
                }

                var formula = (float) (args.Component.WoundSeverityPoint / _bleedsScalingTime * component.ScalingSpeed);
                component.ScalingFinishesAt = _gameTiming.CurTime + TimeSpan.FromSeconds(formula);
                component.ScalingStartsAt = _gameTiming.CurTime;

                // wounds that BLEED will not HEAL.
                component.IsBleeding = true;
            }
        }

        Dirty(uid, component);
    }

    /// <summary>
    /// Turns an existing bleeding wound into a deep vessel injury. The wound
    /// stops tapering, ignores cautery, and can only be closed by a tourniquet
    /// or the surgical bleed-treatment step.
    /// </summary>
    [PublicAPI]
    public bool ApplyBloodVesselTrauma(EntityUid wound, BloodVesselKind kind)
    {
        if (kind == BloodVesselKind.None
            || !TryComp<BleedInflicterComponent>(wound, out var bleeds)
            || !TryComp<WoundComponent>(wound, out var woundComp)
            || bleeds.VesselKind != BloodVesselKind.None)
        {
            return false;
        }

        var multiplier = BleedInflicterComponent.GetVesselBleedMultiplier(kind);
        bleeds.VesselKind = kind;
        bleeds.BleedingAmountRaw = woundComp.WoundSeverityPoint * _bleedingSeverityTrade * multiplier;
        bleeds.Scaling = FixedPoint2.New(1);
        bleeds.IsBleeding = true;
        Dirty(wound, bleeds);
        return true;
    }

    private void OnVesselTraumaRemoved(EntityUid uid, BleedInflicterComponent component, ref TraumaBeingRemovedEvent args)
    {
        if (args.TraumaType != TraumaType.VeinsDamage || component.VesselKind == BloodVesselKind.None)
            return;

        component.VesselKind = BloodVesselKind.None;
        component.BleedingAmountRaw = FixedPoint2.Zero;
        component.SeverityPenalty = FixedPoint2.Zero;
        component.Scaling = FixedPoint2.Zero;
        component.IsBleeding = false;
        Dirty(uid, component);
    }

    private void TryCauterizeBleedingWounds(Entity<WoundableComponent> woundable, HashSet<ProtoId<DamageTypePrototype>> cauterizers)
    {
        // start-backmen: cauterize-nubody
        EntityUid? bodyUid = null;
        if (TryComp<OrganComponent>(woundable, out var organ))
            bodyUid = organ.Body;
        else if (TryComp<BodyPartComponent>(woundable, out var bodyPart))
            bodyUid = bodyPart.Body;

        if (bodyUid is not { } owner || !TryComp<BloodstreamComponent>(owner, out var bloodstream))
            return;
        // end-backmen: cauterize-nubody

        var anyCauterized = false;

        foreach (var wound in _wound.GetWoundableWoundsWithComp<BleedInflicterComponent>(woundable, woundable.Comp))
        {
            var bleeds = wound.Comp2;
            if (!bleeds.IsBleeding)
                continue;

            // Cautery closes surface wounds, not a deep vessel injury.
            if (bleeds.VesselKind != BloodVesselKind.None)
                continue;

            if (!bleeds.CauterizedBy.Any(cauterizers.Contains))
                continue;

            StopWoundBleeding(wound, bleeds);
            anyCauterized = true;
        }

        if (!anyCauterized)
            return;

        // start-backmen: cauterize-nubody
        _audio.PlayPvs(bloodstream.BloodHealedSound, owner);
        _popupSystem.PopupEntity(
            Loc.GetString("bloodstream-component-wounds-cauterized"),
            owner,
            owner,
            PopupType.Medium);
        // end-backmen: cauterize-nubody
    }

    private void StopWoundBleeding(EntityUid wound, BleedInflicterComponent bleeds)
    {
        bleeds.BleedingAmountRaw = 0;
        bleeds.SeverityPenalty = 0;
        bleeds.Scaling = 0;
        bleeds.IsBleeding = false;
        Dirty(wound, bleeds);
    }

    /// <summary>
    /// Add a bleed-ability modifier on woundable
    /// </summary>
    /// <param name="woundable">Entity uid of the woundable to apply the modifiers</param>
    /// <param name="identifier">string identifier of the modifier</param>
    /// <param name="priority">Priority of the said modifier</param>
    /// <param name="canBleed">Should the wounds bleed?</param>
    /// <param name="force">If forced, won't stop after failing to apply one modifier</param>
    /// <param name="woundableComp">Woundable Component</param>
    /// <returns>Return true if applied</returns>
    [PublicAPI]
    public bool TryAddBleedModifier(
        EntityUid woundable,
        string identifier,
        int priority,
        bool canBleed,
        bool force = false,
        WoundableComponent? woundableComp = null)
    {
        if (!_woundableQuery.Resolve(woundable, ref woundableComp))
            return false;

        foreach (var woundEnt in _wound.GetWoundableWoundsWithComp<BleedInflicterComponent>(woundable, woundableComp))
        {
            if (TryAddBleedModifier(woundEnt, identifier, priority, canBleed, woundEnt.Comp2))
                continue;

            if (!force)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Add a bleed-ability modifier
    /// </summary>
    /// <param name="uid">Entity uid of the wound</param>
    /// <param name="identifier">string identifier of the modifier</param>
    /// <param name="priority">Priority of the said modifier</param>
    /// <param name="canBleed">Should the wound bleed?</param>
    /// <param name="comp">Bleed Inflicter Component</param>
    /// <returns>Return true if applied</returns>
    [PublicAPI]
    public bool TryAddBleedModifier(
        EntityUid uid,
        string identifier,
        int priority,
        bool canBleed,
        BleedInflicterComponent? comp = null)
    {
        if (!BleedsQuery.Resolve(uid, ref comp))
            return false;

        if (!comp.BleedingModifiers.TryAdd(identifier, (priority, canBleed)))
            return false;

        Dirty(uid, comp);
        return true;
    }

    /// <summary>
    /// Remove a bleed-ability modifier from a woundable
    /// </summary>
    /// <param name="uid">Entity uid of the woundable</param>
    /// <param name="identifier">string identifier of the modifier</param>
    /// <param name="force">If forced, won't stop applying modifiers after failing one wound</param>
    /// <param name="woundable">Woundable Component</param>
    /// <returns>Returns true if removed all modifiers ON WOUNDABLE</returns>
    [PublicAPI]
    public bool TryRemoveBleedModifier(
        EntityUid uid,
        string identifier,
        bool force = false,
        WoundableComponent? woundable = null)
    {
        if (!_woundableQuery.Resolve(uid, ref woundable))
            return false;

        foreach (var woundEnt in _wound.GetWoundableWoundsWithComp<BleedInflicterComponent>(uid, woundable))
        {
            if (TryRemoveBleedModifier(woundEnt, identifier, woundEnt.Comp2))
                continue;

            if (!force)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Remove a bleed-ability modifier
    /// </summary>
    /// <param name="uid">Entity uid of the wound</param>
    /// <param name="identifier">string identifier of the modifier</param>
    /// <param name="comp">Bleed Inflicter Component</param>
    /// <returns>Return true if removed</returns>
    public bool TryRemoveBleedModifier(
        EntityUid uid,
        string identifier,
        BleedInflicterComponent? comp = null)
    {
        if (!BleedsQuery.Resolve(uid, ref comp))
            return false;

        if (!comp.BleedingModifiers.Remove(identifier))
            return false;

        Dirty(uid, comp);
        return true;
    }

    /// <summary>
    /// Redact a modifiers meta data
    /// </summary>
    /// <param name="wound">The wound entity uid</param>
    /// <param name="identifier">Identifier of the modifier</param>
    /// <param name="priority">Priority to set</param>
    /// <param name="canBleed">Should it bleed?</param>
    /// <param name="bleeds">Bleed Inflicter Component</param>
    /// <returns>true if was changed</returns>
    [PublicAPI]
    public bool ChangeBleedsModifierMetadata(
        EntityUid wound,
        string identifier,
        bool canBleed,
        int? priority,
        BleedInflicterComponent? bleeds = null)
    {
        if (!BleedsQuery.Resolve(wound, ref bleeds))
            return false;

        if (!bleeds.BleedingModifiers.TryGetValue(identifier, out var pair))
            return false;

        bleeds.BleedingModifiers[identifier] = (Priority: priority ?? pair.Priority, CanBleed: canBleed);
        return true;
    }

    /// <summary>
    /// Redact a modifiers meta data
    /// </summary>
    /// <param name="wound">The wound entity uid</param>
    /// <param name="identifier">Identifier of the modifier</param>
    /// <param name="priority">Priority to set</param>
    /// <param name="canBleed">Should it bleed?</param>
    /// <param name="bleeds">Bleed Inflicter Component</param>
    /// <returns>true if was changed</returns>
    [PublicAPI]
    public bool ChangeBleedsModifierMetadata(
        EntityUid wound,
        string identifier,
        int priority,
        bool? canBleed,
        BleedInflicterComponent? bleeds = null)
    {
        if (!BleedsQuery.Resolve(wound, ref bleeds))
            return false;

        if (!bleeds.BleedingModifiers.TryGetValue(identifier, out var pair))
            return false;

        bleeds.BleedingModifiers[identifier] = (Priority: priority, CanBleed: canBleed ?? pair.CanBleed);
        return true;
    }
    // backmen edit end
}
