using Content.IntegrationTests.Fixtures;
using Content.Server.Body.Systems;
using Content.Shared.Body.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

/// <summary>
/// Losing the lethal share of blood must push consciousness all the way to death, not only to critical.
/// </summary>
[TestFixture]
public sealed class BloodlossDeathTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task LethalBloodloss_KillsConsciousMob()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);

            var bloodstream = entMan.System<BloodstreamSystem>();
            var blood = entMan.GetComponent<BloodstreamComponent>(human);
            Assert.That(bloodstream.TryModifyBloodLevel((human, blood), -blood.BloodReferenceSolution.Volume), Is.True);
        });

        await Pair.RunTicksSync(150);

        await Server.WaitAssertion(() =>
        {
            var mobState = Server.EntMan.System<MobStateSystem>();
            Assert.That(mobState.IsDead(human), Is.True,
                "Bloodloss at or below the lethal threshold must kill a Consciousness mob.");
        });
    }
}
