using Content.IntegrationTests.Fixtures;
using Content.Server.Backmen.DelayedDeath;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Body;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

/// <summary>
/// Delayed death is tied to both heart and brain presence, regardless of the order they return to the body.
/// </summary>
[TestFixture]
public sealed class HeartDelayedDeathTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task BrainReturnedAfterHeart_ClearsDelayedDeath()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var human = entMan.SpawnEntity(MobHuman, map.MapCoords);
            var body = entMan.System<BodySystem>();
            var organs = entMan.System<BkmBodySharedSystem>();

            Assert.That(body.TryGetOrganByCategory(human, "Heart", out var heart), Is.True);
            Assert.That(body.TryGetOrganByCategory(human, "Brain", out var brain), Is.True);
            var heartOrgan = entMan.GetComponent<OrganComponent>(heart);
            var brainOrgan = entMan.GetComponent<OrganComponent>(brain);

            Assert.That(organs.RemoveOrgan(heart, heartOrgan), Is.True);
            Assert.That(entMan.HasComponent<DelayedDeathComponent>(human), Is.True,
                "Removing the heart must start delayed death.");

            Assert.That(organs.RemoveOrgan(brain, brainOrgan), Is.True);
            Assert.That(organs.InsertOrganIntoBody(human, heart, null, heartOrgan), Is.True);
            Assert.That(entMan.HasComponent<DelayedDeathComponent>(human), Is.True,
                "A body without a brain must keep its heart-removal delayed death.");

            Assert.That(organs.InsertOrganIntoBody(human, brain, null, brainOrgan), Is.True);
            Assert.That(entMan.HasComponent<DelayedDeathComponent>(human), Is.False,
                "Returning the brain after the heart must clear delayed death.");
        });
    }
}
