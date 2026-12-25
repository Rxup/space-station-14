using Content.Shared.Backmen.Body;
using Content.Shared.Backmen.Body.OrganRelations;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery.Wounds;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Backmen.Surgery.Wounds.Systems;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.FixedPoint;
using Content.Shared.Zombies;
using Robust.Shared.Containers;

namespace Content.Server.Backmen.Surgery.Trauma.Systems;

/// <summary>
/// Tears a limb off when a single hit deals far more damage than the limb can absorb.
/// Normal wound loss still requires grinding integrity to zero; this is the "overkill" path
/// for armor-piercing rounds, high-power weapons and explosions.
/// </summary>
/// <remarks>
/// Both damage routes end in <see cref="WoundsChangedEvent"/> on the limb, raised by
/// <c>WoundSystem.GetWoundsChanged</c> once the hit has been applied: direct part damage
/// (explosions, landmines, ...) raises it from <c>WoundSystem.OnWoundableDamageDealt</c>, while
/// body-routed damage (bullets, melee) raises it from the consciousness damage handler.
/// A hit cancelled by <c>BeforeDamageChangedEvent</c> (godmode, blocking, ...) never reaches
/// <c>GetWoundsChanged</c>, so it leaves no event and cannot sever a limb. The event carries the
/// added wound severities and per-wound deltas of this call only, never accumulated severity.
/// <para>
/// The subscription is on <see cref="OrganComponent"/> (every limb is an external organ) because
/// the event bus allows only one directed handler per component/event pair, and
/// <see cref="WoundSystem"/> already owns <see cref="WoundableComponent"/> + <see cref="WoundsChangedEvent"/>.
/// </para>
/// </remarks>
public sealed partial class LimbOverkillSystem : EntitySystem
{
    /// <summary>
    /// A single hit must deal at least this multiple of the limb's integrity cap to tear it off.
    /// E.g. an arm (35) needs 45.5 damage, a hand/foot (27) needs 35.1.
    /// </summary>
    public const float OverkillIntegrityMultiplier = 1.3f;

    [Dependency] private WoundSystem _wounds = default!;
    [Dependency] private BkmBodySharedSystem _body = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    /// <summary>
    /// Limbs currently being severed, to guarantee a re-entrant event cannot amputate twice.
    /// </summary>
    private readonly HashSet<EntityUid> _amputating = new();

    public override void Initialize()
    {
        base.Initialize();

        // The event bus only allows one directed handler per component/event pair and WoundSystem
        // already listens on WoundableComponent, so listen on OrganComponent (held by every limb).
        SubscribeLocalEvent<OrganComponent, WoundsChangedEvent>(OnLimbWoundsChanged);
    }

    /// <summary>
    /// Minimum damage a single hit must deal to tear off this woundable.
    /// </summary>
    public static FixedPoint2 GetOverkillThreshold(FixedPoint2 integrityCap)
        => integrityCap * OverkillIntegrityMultiplier;

    private void OnLimbWoundsChanged(Entity<OrganComponent> ent, ref WoundsChangedEvent args)
    {
        if (!TryComp<WoundableComponent>(ent, out var woundable))
            return;

        // Internal re-reports (RaiseWoundEvents, RemoveWound, transferred wounds) use the
        // woundable itself as the origin and are not new hits.
        if (!args.DamageIncreased || args.Origin == ent.Owner)
            return;

        // AddedWounds holds the starting severity of wounds created by this call and ChangedWounds
        // holds only this call's delta for existing wounds. This is the hit, not the running total.
        var damage = FixedPoint2.Zero;
        foreach (var wound in args.AddedWounds)
        {
            if (wound.Comp.WoundSeverityPoint > FixedPoint2.Zero)
                damage += wound.Comp.WoundSeverityPoint;
        }

        foreach (var delta in args.ChangedWounds.Values)
        {
            if (delta > FixedPoint2.Zero)
                damage += delta;
        }

        TrySeverLimb((ent, woundable), damage);
    }

    private void TrySeverLimb(Entity<WoundableComponent> ent, FixedPoint2 damage)
    {
        if (damage <= FixedPoint2.Zero)
            return;

        var (limb, woundable) = ent;

        if (woundable.IntegrityCap <= FixedPoint2.Zero || damage < GetOverkillThreshold(woundable.IntegrityCap))
            return;

        if (!CanSeverLimb(ent) || !_amputating.Add(limb))
            return;

        try
        {
            // Re-check after the guard: state may have changed while the other handler ran.
            if (!CanSeverLimb(ent))
                return;

            // The severed limb is ruined tissue, not a reattachable surgical amputation.
            EnsureComp<DestroyedOrganComponent>(limb);
            _wounds.AmputateWoundable(woundable.ParentWoundable!.Value, limb, woundable);
            Log.Debug($"Overkill severed {ToPrettyString(limb)} with {damage} damage in a single hit.");
        }
        finally
        {
            _amputating.Remove(limb);
        }
    }

    private bool CanSeverLimb(Entity<WoundableComponent> ent)
    {
        var (limb, woundable) = ent;

        if (TerminatingOrDeleted(limb) || EntityManager.IsQueuedForDeletion(limb))
            return false;

        // The existing wound-loss or dismemberment path already took care of this part.
        if (woundable.WoundableSeverity == WoundableSeverity.Loss)
            return false;

        if (woundable.ParentWoundable is not { } parent || TerminatingOrDeleted(parent))
            return false;

        if (!TryComp<WoundableComponent>(parent, out _))
            return false;

        // Already detached into a bundle, even if something failed to mark it as Loss.
        if (_containers.TryGetContainingContainer(limb, out var container)
            && HasComp<BkmDetachedBodyComponent>(container!.Owner))
            return false;

        if (!_body.TryGetWoundableBodyPartInfo(limb, out var bodyUid, out var partType, out _))
            return false;

        if (HasComp<ZombieComponent>(bodyUid))
            return false;

        if (!IsSeverableLimb(partType))
            return false;

        // Do not cut a limb loose from a parent that belongs to a different body.
        if (!_body.TryGetWoundableBodyPartInfo(parent, out var parentBodyUid, out _, out _)
            || parentBodyUid != bodyUid)
            return false;

        return true;
    }

    private static bool IsSeverableLimb(BodyPartType partType)
        => partType is BodyPartType.Arm
            or BodyPartType.Hand
            or BodyPartType.Leg
            or BodyPartType.Foot;
}
