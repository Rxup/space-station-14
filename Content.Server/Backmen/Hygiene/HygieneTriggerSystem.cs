using Content.Shared.Backmen.Hygiene;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server.Backmen.Hygiene;

/// <summary>
/// Applies stains from bleeds, vomit and melee hits.
/// </summary>
public sealed partial class HygieneTriggerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;
    [Dependency] private StainSystem _stains = default!;
    [Dependency] private EntityQuery<BloodstreamComponent> _bloodstreamQuery = default!;

    private readonly Dictionary<EntityUid, (EntityUid Attacker, TimeSpan ExpiresAt)> _pendingMeleeHits = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VomitedEvent>(OnVomited);
        SubscribeLocalEvent<MeleeWeaponComponent, MeleeHitEvent>(OnMeleeHit);
        SubscribeLocalEvent<DamageableComponent, DamageChangedEvent>(OnDamageChanged);
        SubscribeLocalEvent<BloodstreamBleedTickEvent>(OnBleedTick);
    }

    private void OnVomited(ref VomitedEvent args)
    {
        if (!Exists(args.Uid) || args.Solution.Volume <= FixedPoint2.Zero)
            return;

        var amount = MathF.Min(args.Solution.Volume.Float() * 0.3f, 4f);
        _stains.StainMob(args.Uid, args.Solution, amount, StainRegion.Body);
    }

    private void OnMeleeHit(Entity<MeleeWeaponComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || args.Handled || args.HitEntities.Count == 0)
            return;

        var user = args.User;
        if (!Exists(user) || TerminatingOrDeleted(user))
            return;

        var expires = _timing.CurTime + TimeSpan.FromSeconds(0.1);
        foreach (var target in args.HitEntities)
        {
            if (target == user || TerminatingOrDeleted(target) || !_bloodstreamQuery.HasComp(target))
                continue;

            _pendingMeleeHits[target] = (user, expires);
        }
    }

    private void OnDamageChanged(Entity<DamageableComponent> ent, ref DamageChangedEvent args)
    {
        if (args.Origin is not { } attacker
            || args.DamageDelta is not { } delta
            || !args.DamageIncreased
            || !_pendingMeleeHits.TryGetValue(ent.Owner, out var pending)
            || pending.Attacker != attacker
            || _timing.CurTime > pending.ExpiresAt)
            return;

        _pendingMeleeHits.Remove(ent.Owner);

        var damage = delta.GetTotal().Float();
        if (damage <= 0f
            || TerminatingOrDeleted(attacker)
            || !_bloodstreamQuery.TryComp(ent.Owner, out var blood)
            || !_solutionContainer.ResolveSolution(ent.Owner, blood.BloodSolutionName, ref blood.BloodSolution, out var solution)
            || solution.Volume <= FixedPoint2.Zero)
            return;

        var amount = Math.Clamp(damage * 0.25f, 0.5f, 3f);
        _stains.StainMob(attacker, solution, amount, StainRegion.Hands);
    }

    private void OnBleedTick(ref BloodstreamBleedTickEvent args)
    {
        if (args.BleedAmount <= 0f
            || TerminatingOrDeleted(args.Uid)
            || _container.IsEntityOrParentInContainer(args.Uid)
            || !_bloodstreamQuery.TryComp(args.Uid, out var blood)
            || blood.BloodReferenceSolution.Volume <= FixedPoint2.Zero)
            return;

        var amount = Math.Clamp(args.BleedAmount * 0.2f, 0.2f, 2f);
        _stains.StainMob(args.Uid, blood.BloodReferenceSolution, amount, StainRegion.Body);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_pendingMeleeHits.Count == 0)
            return;

        var now = _timing.CurTime;
        List<EntityUid>? expired = null;
        foreach (var (target, pending) in _pendingMeleeHits)
        {
            if (!TerminatingOrDeleted(target) && now <= pending.ExpiresAt)
                continue;

            (expired ??= new List<EntityUid>()).Add(target);
        }

        if (expired == null)
            return;

        foreach (var target in expired)
            _pendingMeleeHits.Remove(target);
    }
}
