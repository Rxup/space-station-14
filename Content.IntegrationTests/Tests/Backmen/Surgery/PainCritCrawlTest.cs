using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Movement;
using Content.Server.Backmen.Surgery.Pain.Systems;
using Content.Shared.Backmen.CCVar;
using Content.Shared.Backmen.Surgery.Consciousness.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.Backmen.Surgery;

[TestFixture]
[EnsureCVar(Side.Server, typeof(CCVars), nameof(CCVars.PainEnabled), true)]
public sealed class PainCritCrawlTest : MovementTest
{
    [Test]
    public async Task PainShock_CanCrawlAcrossTheFloor()
    {
        await Server.WaitPost(() =>
        {
            var painSys = Server.EntMan.System<ServerPainSystem>();
            var consciousness = Server.EntMan.GetComponent<ConsciousnessComponent>(SPlayer);
            painSys.ForcePainCrit(consciousness.NerveSystem!.Value, TimeSpan.FromSeconds(30));
        });

        await RunSeconds(0.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.GetComponent<MobStateComponent>(SPlayer).CurrentState,
                Is.EqualTo(MobState.SoftCritical));
        });

        var start = Transform.GetWorldPosition(SPlayer).X;
        await Move(DirectionFlag.East, 1f);
        var finish = Transform.GetWorldPosition(SPlayer).X;

        Assert.That(finish - start, Is.GreaterThan(0.05f),
            "A patient in pain-shock SoftCritical must be able to crawl across the floor.");
    }
}
