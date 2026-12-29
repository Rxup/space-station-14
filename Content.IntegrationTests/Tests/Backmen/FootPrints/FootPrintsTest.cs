using System.Numerics;
using Content.Server.Backmen.Hygiene;
using Content.IntegrationTests.Tests.Interaction;
using Content.IntegrationTests.Tests.Movement;
using Content.Shared.Backmen.FootPrint;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Slippery;
using Content.Shared.StepTrigger.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.FootPrints;

public sealed class FootPrintsTest : MovementTest
{
    private static readonly ProtoId<ReagentPrototype> BloodId = "Blood";

    protected override int Tiles => 5;

    [Test]
    public async Task WalkingThroughBloodLeavesPrints()
    {
        EntityUid puddle = default;

        await Server.WaitPost(() =>
        {
            var coords = Transform.WithEntityId(MapData.GridCoords.Offset(new Vector2(1.5f, 0.5f)), MapData.MapUid);
            puddle = SEntMan.SpawnAtPosition("Puddle", coords);

            var solutionContainer = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutionContainer.TryGetSolution(puddle, "puddle", out var solutionEnt, out var solution), Is.True);
            solution!.AddReagent(BloodId, FixedPoint2.New(30));
            solutionContainer.UpdateChemicals(solutionEnt!.Value);

            // The test checks footprint spawning, not slipping.
            SEntMan.EnsureComponent<NoSlipComponent>(SPlayer);
        });

        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<PuddleFootPrintsComponent>(puddle), Is.True,
                "Puddles must have PuddleFootPrintsComponent.");
            Assert.That(SEntMan.HasComponent<FootPrintsComponent>(SPlayer), Is.True,
                "Humans must have FootPrintsComponent.");

            var appearance = SEntMan.System<SharedAppearanceSystem>();
            Assert.That(appearance.TryGetData<Color>(puddle, PuddleVisuals.SolutionColor, out _), Is.True,
                "The blood puddle did not get its color appearance data.");
        });

        await Move(DirectionFlag.East, 1.5f);
        await RunSeconds(0.5f);

        await Server.WaitAssertion(() =>
        {
            var prints = SEntMan.GetComponent<FootPrintsComponent>(SPlayer);
            Assert.That(prints.PrintsColor.A, Is.GreaterThan(0f),
                "Walking through blood did not give the player visible footprint color.");

            var footprintCount = 0;
            var hasBlood = false;
            var solutionContainer = SEntMan.System<SharedSolutionContainerSystem>();
            var query = SEntMan.EntityQueryEnumerator<FootPrintComponent>();
            while (query.MoveNext(out var uid, out var footprint))
            {
                footprintCount++;
                if (solutionContainer.TryGetSolution(uid, footprint.SolutionName, out _, out var solution)
                    && solution!.ContainsPrototype(BloodId))
                {
                    hasBlood = true;
                    Assert.That(SEntMan.GetComponent<StepTriggerComponent>(uid).Active, Is.False,
                        "Blood footprints must not be slippery.");
                }
            }

            Assert.That(footprintCount, Is.GreaterThan(0), "Walking through blood did not spawn any footprints.");
            Assert.That(hasBlood, Is.True, "Spawned footprints did not receive any reagent from the puddle.");
        });

        await Move(DirectionFlag.East, 2f);
        await RunSeconds(0.5f);

        await Server.WaitAssertion(() =>
        {
            var footprints = 0;
            var emptyFootprints = 0;
            var solutionContainer = SEntMan.System<SharedSolutionContainerSystem>();
            var query = SEntMan.EntityQueryEnumerator<FootPrintComponent>();
            while (query.MoveNext(out var uid, out var footprint))
            {
                footprints++;
                if (solutionContainer.TryGetSolution(uid, footprint.SolutionName, out _, out var solution)
                    && solution!.Volume <= FixedPoint2.Zero)
                    emptyFootprints++;
            }

            Assert.That(footprints, Is.GreaterThanOrEqualTo(2),
                "Walking beyond the puddle should leave several visible prints.");
            Assert.That(emptyFootprints, Is.GreaterThan(0),
                "Prints beyond the finite reagent stock should stay visible with an empty solution.");
        });

        await Server.WaitAssertion(() =>
        {
            var prints = SEntMan.GetComponent<FootPrintsComponent>(SPlayer);
            SEntMan.System<StainSystem>().WashMob(SPlayer, 1f, true);

            Assert.That(prints.PrintsColor.A, Is.Zero,
                "Washing a mob must clear its footprint residue, including bare feet.");
            Assert.That(prints.ReagentToTransfer, Is.Null,
                "Washing a mob must clear its stored footprint reagent.");
        });
    }
}
