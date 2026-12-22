using Content.IntegrationTests.Fixtures;
using Content.Server.Stunnable;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Backmen.Surgery;

[TestFixture]
public sealed class StandingRecoveryTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task HealedFromCritical_RestoresAutoStand()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var human = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            var stun = entMan.System<StunSystem>();
            var mobState = entMan.System<MobStateSystem>();

            Assert.That(stun.TryKnockdown(human, TimeSpan.FromSeconds(30), force: true), Is.True);
            var knockedDown = entMan.GetComponent<KnockedDownComponent>(human);
            Assert.That(knockedDown.AutoStand, Is.True);

            mobState.ChangeMobState(human, MobState.Critical);
            Assert.That(knockedDown.AutoStand, Is.False,
                "A patient in critical condition must stay down.");

            mobState.ChangeMobState(human, MobState.Alive);
            Assert.That(knockedDown.AutoStand, Is.True,
                "Healing back to Alive must restore auto-stand, otherwise the LayingDown key cannot start standing up.");
        });
    }
}
