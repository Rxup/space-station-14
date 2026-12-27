using Content.IntegrationTests.Fixtures;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Throwing;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Backmen.Items;

[TestFixture]
public sealed class ThrownGlassBottleTest : GameTest
{
    [Test]
    public async Task FallingBeerBottleBreaks()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitRunTicks(2);

        EntityUid bottle = default;
        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            bottle = entMan.SpawnEntity("DrinkBeerBottleFull", map.MapCoords);

            var land = new LandEvent(null, false);
            entMan.EventBus.RaiseLocalEvent(bottle, ref land);
        });
        await Server.WaitRunTicks(2);

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            Assert.That(entMan.Deleted(bottle), Is.True,
                "The original bottle should be destroyed when it breaks.");

            var brokenBottles = 0;
            var query = entMan.AllEntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == "BrokenBottle")
                    brokenBottles++;
            }

            Assert.That(brokenBottles, Is.EqualTo(1),
                "Breaking a beer bottle should spawn exactly one broken bottle.");
        });
    }

    [Test]
    public async Task FallingEmergencyMedipenDoesNotSpill()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitRunTicks(2);

        EntityUid medipen = default;
        FixedPoint2 volumeBefore = default;
        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var solutionSystem = entMan.System<SharedSolutionContainerSystem>();
            medipen = entMan.SpawnEntity("EmergencyMedipen", map.MapCoords);

            Assert.That(solutionSystem.TryGetSolution(medipen, "hypospray", out _, out var solution), Is.True);
            volumeBefore = solution.Volume;

            var land = new LandEvent(null, false);
            entMan.EventBus.RaiseLocalEvent(medipen, ref land);
        });
        await Server.WaitRunTicks(2);

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var solutionSystem = entMan.System<SharedSolutionContainerSystem>();

            Assert.That(entMan.Deleted(medipen), Is.False);
            Assert.That(volumeBefore, Is.GreaterThan(FixedPoint2.Zero));
            Assert.That(solutionSystem.TryGetSolution(medipen, "hypospray", out _, out var solution), Is.True);
            Assert.That(solution.Volume, Is.EqualTo(volumeBefore),
                "A thrown medipen should not lose its dose on landing.");
        });
    }
}
