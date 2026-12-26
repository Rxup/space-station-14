using Content.IntegrationTests.Fixtures;
using Content.Server.NPC;
using Content.Server.NPC.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Backmen.NPC;

[TestFixture]
public sealed class SoftCritTargetingTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
    };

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

    [Test]
    public async Task SoftCritTargetIsActuallyAttacked()
    {
        var map = await Pair.CreateTestMap();
        EntityUid target = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            entMan.SpawnAtPosition("MobCarp", map.GridCoords);
            target = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            entMan.System<MobStateSystem>().ChangeMobState(target, MobState.SoftCritical);
        });

        await Pair.RunSeconds(5);

        await Server.WaitAssertion(() =>
        {
            var damage = Server.EntMan.System<DamageableSystem>().GetTotalDamage(target);
            Assert.That(damage, Is.GreaterThan(FixedPoint2.Zero),
                "An aggressive mob must actually start attacking a soft-critical target.");
        });
    }
}
