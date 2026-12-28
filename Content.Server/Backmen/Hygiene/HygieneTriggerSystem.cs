using Content.Shared.Backmen.Hygiene;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Medical;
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

    private static readonly TimeSpan BleedInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextBleed;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VomitedEvent>(OnVomited);
        SubscribeLocalEvent<MeleeWeaponComponent, MeleeHitEvent>(OnMeleeHit);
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

        var damage = args.BaseDamage.GetTotal().Float();
        if (damage <= 0f)
            return;

        foreach (var target in args.HitEntities)
        {
            if (target == user || TerminatingOrDeleted(target))
                continue;

            if (!TryComp<BloodstreamComponent>(target, out var blood)
                || !_solutionContainer.ResolveSolution(target, blood.BloodSolutionName, ref blood.BloodSolution, out var solution)
                || solution.Volume <= FixedPoint2.Zero)
                continue;

            var amount = Math.Clamp(damage * 0.25f, 0.5f, 3f);
            _stains.StainMob(user, solution, amount, StainRegion.Hands);
            return;
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextBleed)
            return;

        _nextBleed = now + BleedInterval;

        var query = EntityQueryEnumerator<BloodstreamComponent>();
        while (query.MoveNext(out var uid, out var blood))
        {
            if (blood.BleedAmount <= 0f
                || _container.IsEntityOrParentInContainer(uid)
                || blood.BloodReferenceSolution.Volume <= FixedPoint2.Zero)
                continue;

            var amount = Math.Clamp(blood.BleedAmount * 0.2f, 0.2f, 2f);
            _stains.StainMob(uid, blood.BloodReferenceSolution, amount, StainRegion.Body);
        }
    }
}
