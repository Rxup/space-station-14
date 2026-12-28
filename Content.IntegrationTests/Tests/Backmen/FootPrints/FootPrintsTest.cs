using System.Numerics;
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
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests.Backmen.FootPrints;

public sealed class FootPrintsTest : MovementTest
{
    private static readonly ProtoId<ReagentPrototype> BloodId = "Blood";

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
            EntityUid? footprintUid = null;
            var solutionContainer = SEntMan.System<SharedSolutionContainerSystem>();
            var query = SEntMan.EntityQueryEnumerator<FootPrintComponent>();
            while (query.MoveNext(out var uid, out var footprint))
            {
                footprintCount++;
                footprintUid ??= uid;
                if (solutionContainer.TryGetSolution(uid, footprint.SolutionName, out _, out var solution)
                    && solution!.ContainsPrototype(BloodId))
                {
                    hasBlood = true;
                }
            }

            Assert.That(footprintCount, Is.GreaterThan(0), "Walking through blood did not spawn any footprints.");
            Assert.That(hasBlood, Is.True, "Spawned footprints did not receive any reagent from the puddle.");

            Assert.That(footprintUid, Is.Not.Null);
            Assert.That(SEntMan.TryGetComponent<TimedDespawnComponent>(footprintUid!.Value, out var despawn), Is.True,
                "Footprints must expire so they cannot accumulate for the whole round.");
            Assert.That(despawn!.Lifetime, Is.GreaterThan(0f));
            Assert.That(despawn.Lifetime, Is.LessThanOrEqualTo(120f));
            Assert.That(SEntMan.HasComponent<SlipperyComponent>(footprintUid.Value), Is.False,
                "Footprints should not be slippery physics hazards.");
            Assert.That(SEntMan.HasComponent<StepTriggerComponent>(footprintUid.Value), Is.False,
                "Footprints should not keep a StepTrigger collider active.");
        });
    }
}
