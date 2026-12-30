using Content.Shared.Backmen.Hygiene;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Robust.Shared.Containers;

namespace Content.Server.Backmen.Hygiene;

/// <summary>
/// Applies stains from bleeds, vomit and melee hits.
/// </summary>
public sealed partial class HygieneTriggerSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;
    [Dependency] private StainSystem _stains = default!;
    [Dependency] private EntityQuery<BloodstreamComponent> _bloodstreamQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VomitedEvent>(OnVomited);
        SubscribeLocalEvent<MeleeDamageDealtEvent>(OnMeleeDamageDealt);
        SubscribeLocalEvent<BloodstreamBleedTickEvent>(OnBleedTick);
    }

    private void OnVomited(ref VomitedEvent args)
    {
        if (!Exists(args.Uid) || args.Solution.Volume <= FixedPoint2.Zero)
            return;

        var amount = FixedPoint2.Min(args.Solution.Volume * 0.3f, FixedPoint2.New(4f));
        _stains.StainMob(args.Uid, args.Solution, amount, StainRegion.Body, args.Uid);
    }

    private void OnMeleeDamageDealt(ref MeleeDamageDealtEvent args)
    {
        var target = args.Target;
        var damage = args.Damage.GetTotal();
        if (damage <= FixedPoint2.Zero
            || TerminatingOrDeleted(args.User)
            || TerminatingOrDeleted(target)
            || !_bloodstreamQuery.TryComp(target, out var blood)
            || !_solutionContainer.ResolveSolution(target, blood.BloodSolutionName, ref blood.BloodSolution, out var solution)
            || solution.Volume <= FixedPoint2.Zero)
            return;

        var amount = FixedPoint2.New(Math.Clamp(damage.Float() * 0.25f, 0.5f, 3f));
        _stains.StainMob(args.User, solution, amount, StainRegion.Hands, target);
    }

    private void OnBleedTick(ref BloodstreamBleedTickEvent args)
    {
        if (args.BleedAmount <= 0f
            || TerminatingOrDeleted(args.Uid)
            || _container.IsEntityOrParentInContainer(args.Uid)
            || !_bloodstreamQuery.TryComp(args.Uid, out var blood)
            || !_solutionContainer.ResolveSolution(args.Uid, blood.BloodSolutionName, ref blood.BloodSolution, out var solution)
            || solution.Volume <= FixedPoint2.Zero)
            return;

        var amount = FixedPoint2.New(Math.Clamp(args.BleedAmount * 0.2f, 0.2f, 2f));
        _stains.StainMob(args.Uid, solution, amount, StainRegion.Body, args.Uid);
    }
}
