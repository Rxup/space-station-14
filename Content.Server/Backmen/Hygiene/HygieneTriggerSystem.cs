using System.Linq;
using Content.Shared.Backmen.Hygiene;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.Medical;
using Robust.Shared.Containers;
using Robust.Shared.Physics.Events;
using Robust.Shared.Timing;

namespace Content.Server.Backmen.Hygiene;

/// <summary>
/// Applies stains from bleeds, vomit and walking through puddles.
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
        SubscribeLocalEvent<PuddleComponent, EndCollideEvent>(OnPuddleStep);
    }

    private void OnVomited(ref VomitedEvent args)
    {
        if (!Exists(args.Uid) || args.Solution.Volume <= FixedPoint2.Zero)
            return;

        var amount = MathF.Min(args.Solution.Volume.Float() * 0.3f, 4f);
        _stains.StainMob(args.Uid, args.Solution, amount, StainRegion.Body);
    }

    private void OnPuddleStep(Entity<PuddleComponent> ent, ref EndCollideEvent args)
    {
        var puddle = ent.Comp;
        if (!_solutionContainer.ResolveSolution(ent.Owner, puddle.SolutionName, ref puddle.Solution, out var solution)
            || solution.Volume <= FixedPoint2.Zero
            || !Exists(args.OtherEntity))
            return;

        var amount = MathF.Min(2f, solution.Volume.Float() * 0.25f);
        _stains.StainMob(args.OtherEntity, solution, amount, StainRegion.Feet);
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
