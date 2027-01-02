using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared.Backmen.Circulation;
using Content.Shared.Backmen.Surgery.Traumas.Components;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using JetBrains.Annotations;

namespace Content.Shared.Backmen.Surgery.Wounds.Systems;

public partial class WoundSystem
{
    #region Public API

    [PublicAPI]
    public bool TryHaltAllBleeding(EntityUid woundable, WoundableComponent? component = null, bool force = false, bool includeVessels = false)
    {
        if (!WoundableQuery.Resolve(woundable, ref component) || component.Wounds == null || component.Wounds.Count == 0)
            return true;

        foreach (var wound in GetWoundableWounds(woundable, component))
        {
            if (force)
            {
                // For wounds like scars. Temporary for now
                wound.Comp.CanBeHealed = true;
            }

            if (!TryComp<BleedInflicterComponent>(wound, out var bleeds))
                continue;

            if (!includeVessels && bleeds.VesselKind != BloodVesselKind.None)
                continue;

            bleeds.BleedingAmountRaw = 0;
            bleeds.SeverityPenalty = 0;
            bleeds.ScalingLimit = 0;

            bleeds.IsBleeding = false;
        }

        return true;
    }

    [PublicAPI]
    public virtual void ForceHealWoundsOnWoundable(EntityUid woundable,
        out FixedPoint2 healed,
        DamageGroupPrototype? damageGroup = null,
        WoundableComponent? component = null)
    {
        // Server-only execution
        healed = 0;
    }

    [PublicAPI]
    public virtual bool TryHealWoundsOnWoundable(EntityUid woundable,
        FixedPoint2 healAmount,
        out FixedPoint2 healed,
        WoundableComponent? component = null,
        DamageGroupPrototype? damageGroup = null,
        bool ignoreMultipliers = false)
    {
        healed = 0;
        return false;
    }

    [PublicAPI]
    public virtual bool TryHealWoundsOnWoundable(EntityUid woundable,
        FixedPoint2 healAmount,
        string damageType,
        out FixedPoint2 healed,
        WoundableComponent? component = null,
        bool ignoreMultipliers = false)
    {
        healed = 0;
        return false;
    }

    [PublicAPI]
    public bool TryGetWoundableWithMostDamage(
        EntityUid body,
        [NotNullWhen(true)] out Entity<WoundableComponent>? woundable,
        string? damageGroup = null,
        bool healable = false)
    {
        var biggestDamage = FixedPoint2.Zero;

        woundable = null;
        foreach (var woundableId in Body.GetWoundableTargets(body))
        {
            if (!WoundableQuery.TryComp(woundableId, out var woundableComp))
                continue;

            var woundableDamage = GetWoundableSeverityPoint(woundableId, woundableComp, damageGroup, healable);
            if (woundableDamage <= biggestDamage)
                continue;

            biggestDamage = woundableDamage;
            woundable = (woundableId, woundableComp);
        }

        return woundable != null;
    }

    [PublicAPI]
    public bool HasDamageOfType(
        EntityUid woundable,
        string damageType,
        bool healable = false)
    {
        if (healable)
        {
            return GetWoundableWounds(woundable)
                .Where(wound => CanHealWound(wound, wound))
                .Any(wound => wound.Comp.DamageType == damageType);
        }

        return GetWoundableWounds(woundable).Any(wound => wound.Comp.DamageType == damageType);
    }

    [PublicAPI]
    public bool HasDamageOfGroup(
        EntityUid woundable,
        string damageGroup,
        bool healable = false)
    {
        if (healable)
        {
            return GetWoundableWounds(woundable)
                .Where(wound => CanHealWound(wound, wound))
                .Any(wound => wound.Comp.DamageGroup?.ID == damageGroup);
        }

        return GetWoundableWounds(woundable).Any(wound => wound.Comp.DamageGroup?.ID == damageGroup);
    }

    [PublicAPI]
    public FixedPoint2 ApplyHealingRateMultipliers(Entity<WoundComponent?> wound, EntityUid woundable, FixedPoint2 severity, WoundableComponent? component = null)
    {
        if (!WoundableQuery.Resolve(woundable, ref component, false))
            return severity;

        if (!WoundQuery.Resolve(wound.Owner, ref wound.Comp) || !wound.Comp.CanBeHealed)
            return FixedPoint2.Zero;

        var woundHealingMultiplier =
            _prototype.Index<DamageTypePrototype>(WoundQuery.Comp(wound).DamageType).WoundHealingMultiplier;

        if (component.HealingMultipliers.Count == 0)
            return severity * woundHealingMultiplier;

        var toMultiply =
            component.HealingMultipliers.Sum(multiplier => (float) multiplier.Value.Change) / component.HealingMultipliers.Count;
        return severity * toMultiply * woundHealingMultiplier;
    }

    [PublicAPI]
    public virtual bool TryAddHealingRateMultiplier(
        EntityUid owner,
        EntityUid woundable,
        string identifier,
        FixedPoint2 change,
        WoundableComponent? component = null)
    {
        // Server-only execution.
        return false;
    }

    [PublicAPI]
    public virtual bool TryRemoveHealingRateMultiplier(
        EntityUid owner,
        EntityUid woundable,
        WoundableComponent? component = null)
    {
        // Server-only execution.
        return false;
    }

    [PublicAPI]
    public bool CanHealWound(EntityUid wound, WoundComponent? comp = null)
    {
        if (!WoundQuery.Resolve(wound, ref comp))
            return false;

        if (!comp.CanBeHealed)
            return false;

        var holdingWoundable = comp.HoldingWoundable;

        var ev = new WoundHealAttemptOnWoundableEvent((wound, comp));
        RaiseLocalEvent(holdingWoundable, ref ev);

        if (ev.Cancelled)
            return false;

        var ev1 = new WoundHealAttemptEvent((holdingWoundable, Comp<WoundableComponent>(holdingWoundable)));
        RaiseLocalEvent(wound, ref ev1);

        return !ev1.Cancelled;
    }

    // start-backmen: chemical-healing
    /// <summary>
    /// Whether a wound can be healed by bloodstream metabolites (e.g. bicaridine).
    /// Skips bleeding and trauma blocks that still apply to manual treatment items.
    /// </summary>
    [PublicAPI]
    public bool CanChemicallyHealWound(EntityUid wound, WoundComponent? comp = null)
    {
        if (!WoundQuery.Resolve(wound, ref comp))
            return false;

        if (!comp.CanBeHealed)
            return false;

        // A deep vessel injury needs surgical repair; chemicals must not erase
        // the wound and bypass that requirement.
        if (TryComp<BleedInflicterComponent>(wound, out var vesselBleed)
            && vesselBleed.VesselKind != BloodVesselKind.None)
            return false;

        var ev = new WoundHealAttemptOnWoundableEvent((wound, comp));
        RaiseLocalEvent(comp.HoldingWoundable, ref ev);

        return !ev.Cancelled;
    }
    // end-backmen: chemical-healing

    #endregion
}
