using Content.IntegrationTests.Fixtures;
using Content.Server.NPC;
using Content.Server.NPC.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;

namespace Content.IntegrationTests.Tests.Backmen.NPC;

[TestFixture]
public sealed class SoftCritTargetingTest : GameTest
{
    [Test]
    public async Task PrefersAliveTargetAndFallsBackToSoftCrit()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var hunter = entMan.SpawnAtPosition("MobCarp", map.GridCoords);
            var alive = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            var downed = entMan.SpawnAtPosition("MobHuman", map.GridCoords);

            var mobState = entMan.System<MobStateSystem>();
            var utility = entMan.System<NPCUtilitySystem>();

            mobState.ChangeMobState(downed, MobState.SoftCritical);

            var blackboard = new NPCBlackboard();
            blackboard.SetValue(NPCBlackboard.Owner, hunter);

            var result = utility.GetEntities(blackboard, "NearbyMeleeTargets");
            Assert.That(result.GetHighest(), Is.EqualTo(alive),
                "An aggressive mob should prefer a target that is still alive over a soft-critical target.");

            mobState.ChangeMobState(alive, MobState.SoftCritical);

            result = utility.GetEntities(blackboard, "NearbyMeleeTargets");
            Assert.That(result.GetHighest(), Is.EqualTo(alive).Or.EqualTo(downed),
                "A soft-critical target should remain valid when no alive target is available.");
        });
    }
}
