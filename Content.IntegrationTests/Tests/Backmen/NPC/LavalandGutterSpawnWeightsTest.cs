using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.EntityTable;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.NPC;

[TestFixture]
public sealed class LavalandGutterSpawnWeightsTest : GameTest
{
    [Test]
    public async Task GutterSpawnsHaveReducedWeightedChance()
    {
        await Server.WaitAssertion(() =>
        {
            var table = Server.EntMan.System<EntityTableSystem>();
            var tableProto = Server.ProtoMan.Index<EntityTablePrototype>("LavalandGutterSpawns");
            var spawns = table.AverageSpawns(tableProto).ToDictionary(x => x.Item1.Id, x => x.Item2);

            Assert.That(spawns.ContainsKey("DropPodMarkerGutterman"), Is.True);
            Assert.That(spawns.ContainsKey("DropPodMarkerGuttertank"), Is.True);
            Assert.That(spawns["DropPodMarkerGutterman"], Is.EqualTo(0.25));
            Assert.That(spawns["DropPodMarkerGuttertank"], Is.EqualTo(0.25));
            Assert.That(spawns.Values.Sum(), Is.LessThan(1.0),
                "Gutter spawn weights must include a no-spawn outcome to reduce their frequency.");
        });
    }
}
