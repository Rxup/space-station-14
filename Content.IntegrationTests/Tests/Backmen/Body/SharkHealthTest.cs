using Content.IntegrationTests.Fixtures;
using Content.Shared.Backmen.Surgery.Consciousness.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Backmen.Body;

[TestFixture]
public sealed class SharkHealthTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task Shark_UsesBaselineConsciousnessCap()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var human = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            var shark = entMan.SpawnAtPosition("MobPlaf", map.GridCoords);

            var humanConsciousness = entMan.GetComponent<ConsciousnessComponent>(human);
            var sharkConsciousness = entMan.GetComponent<ConsciousnessComponent>(shark);
            var thresholds = entMan.System<MobThresholdSystem>();

            Assert.That(thresholds.TryGetThresholdForState(shark, MobState.Dead, out var deadThreshold), Is.True);
            Assert.That(sharkConsciousness.Cap, Is.EqualTo(humanConsciousness.Cap),
                "Shark consciousness cap should not be lower than the human baseline.");
            Assert.That(sharkConsciousness.Cap, Is.GreaterThan(deadThreshold.Value),
                "Shark should not lose consciousness before its declared death threshold.");
        });
    }
}
