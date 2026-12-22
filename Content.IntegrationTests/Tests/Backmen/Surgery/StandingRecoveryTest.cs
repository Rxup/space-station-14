using Content.IntegrationTests.Fixtures;
using Content.Server.Stunnable;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Standing;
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
        EntityUid human = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            human = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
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
                "Healing back to Alive must restore auto-stand, otherwise the patient never stands up.");

            // Expire the knockdown timer so the stun system performs the automatic stand-up.
            stun.SetKnockdownTime((human, knockedDown), TimeSpan.Zero);
        });

        await Pair.RunTicksSync(120);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.HasComponent<KnockedDownComponent>(human), Is.False,
                "A patient healed back to Alive must be able to stand up automatically.");
            Assert.That(Server.EntMan.System<StandingStateSystem>().IsDown(human), Is.False);
        });
    }

    [Test]
    public async Task HealedFromCritical_PreservesIntentionalNoAutoStand()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var human = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            var stun = entMan.System<StunSystem>();
            var mobState = entMan.System<MobStateSystem>();

            Assert.That(stun.TryKnockdown(human, TimeSpan.FromSeconds(30), autoStand: false, force: true), Is.True);
            var knockedDown = entMan.GetComponent<KnockedDownComponent>(human);
            Assert.That(knockedDown.AutoStand, Is.False);

            mobState.ChangeMobState(human, MobState.Critical);
            mobState.ChangeMobState(human, MobState.Alive);
            Assert.That(knockedDown.AutoStand, Is.False,
                "Reviving must not turn on auto-stand when it was intentionally disabled.");
        });
    }
}
