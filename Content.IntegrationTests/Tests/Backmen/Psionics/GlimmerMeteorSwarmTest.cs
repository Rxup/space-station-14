using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Backmen.StationEvents.Components;
using Content.Server.StationEvents.Components;
using Content.Shared.EntityTable;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Psionics;

[TestFixture]
public sealed class GlimmerMeteorSwarmTest : GameTest
{
    private const string EventId = "GlimmerMeteorSwarm";
    private const string AnnouncementKey = "station-event-glimmer-meteor-swarm-announcement";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task PsiEventPool_ReplacesMassMindSwapWithGlimmerMeteorSwarm()
    {
        var protoMan = Server.ProtoMan;
        var tables = Server.EntMan.System<EntityTableSystem>();

        await Server.WaitAssertion(() =>
        {
            Assert.That(protoMan.TryIndex<EntityTablePrototype>("PsiBackmenEventsTable", out var table), Is.True);

            var spawns = tables.GetSpawns(table).Select(x => x.ToString()).ToList();

            Assert.That(spawns, Does.Not.Contain("MassMindSwap"));
            Assert.That(spawns, Does.Contain(EventId));
            Assert.That(spawns, Does.Contain("GlimmerBreaker"),
                "Other glimmer events must remain in the pool.");
        });
    }

    [Test]
    public async Task GlimmerMeteorSwarm_IsAGlimmerEventThatRunsUntilMeteorWavesFinish()
    {
        var entMan = Server.EntMan;
        var locMan = Server.ResolveDependency<ILocalizationManager>();

        await Server.WaitAssertion(() =>
        {
            var rule = entMan.SpawnEntity(EventId, MapCoordinates.Nullspace);

            Assert.That(entMan.TryGetComponent<GlimmerEventComponent>(rule, out var glimmer), Is.True,
                "GlimmerMeteorSwarm must be gated by glimmer.");
            Assert.That(glimmer!.MinimumGlimmer, Is.EqualTo(400));
            Assert.That(glimmer.MaximumGlimmer, Is.EqualTo(1000));
            Assert.That(glimmer.GlimmerBurnLower, Is.EqualTo(150));
            Assert.That(glimmer.GlimmerBurnUpper, Is.EqualTo(300));

            Assert.That(entMan.HasComponent<MeteorSwarmComponent>(rule), Is.True,
                "GlimmerMeteorSwarm must use the MeteorSwarm game rule.");

            Assert.That(entMan.TryGetComponent<StationEventComponent>(rule, out var stationEvent), Is.True);
            Assert.That(stationEvent!.Duration, Is.Null,
                "The meteor event must stay active until MeteorSwarm ends it, not end on the default one-second timer.");

            Assert.That(locMan.TryGetString(AnnouncementKey, out var announcement), Is.True,
                "The glimmer meteor announcement must be localized.");
            Assert.That(announcement, Is.Not.Null.And.Not.Empty);
        });
    }
}
