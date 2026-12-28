using System.Numerics;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Backmen.Emoting;
using Content.Shared.Backmen.Emoting.Duo;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Emotes;

[TestFixture]
public sealed class EmoteInteractionsTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task ContextInteractionsAndGestureEmotesLoad()
    {
        var testMap = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var protoMan = Server.ProtoMan;

            foreach (var id in new[] { "Wave", "Nod", "Shrug", "Facepalm", "TapFoot", "Think", "SighRelief" })
            {
                Assert.That(protoMan.HasIndex<EmotePrototype>(id), Is.True, $"Missing gesture emote {id}");
            }

            Assert.That(protoMan.HasIndex<DuoEmotePrototype>("HighFive"), Is.True);
            Assert.That(protoMan.Index<EmotePrototype>("Facepalm").Category, Is.EqualTo(EmoteCategory.Hands));
            Assert.That(protoMan.Index<EmotePrototype>("Nod").Category, Is.EqualTo(EmoteCategory.Face));
            Assert.That(protoMan.Index<EmotePrototype>("Shrug").Category, Is.EqualTo(EmoteCategory.Body));

            var left = entMan.SpawnAtPosition("MobHuman", testMap.GridCoords);
            var right = entMan.SpawnAtPosition("MobHuman", testMap.GridCoords.Offset(new Vector2(1f, 0f)));
            var hands = entMan.System<SharedHandsSystem>();
            Assert.That(hands.CountFreeHands(left), Is.GreaterThan(0));
            var item = entMan.SpawnAtPosition("Paper", testMap.GridCoords);
            Assert.That(hands.TryPickupAnyHand(left, item), Is.True);

            var interactions = entMan.System<EmoteInteractionsSystem>().GetInteractions(left, right);
            Assert.That(interactions.Select(i => i.Id), Does.Contain("slap"));
            Assert.That(interactions.Select(i => i.Id), Does.Contain("duo:HighFive"));
            Assert.That(interactions.Select(i => i.Id), Does.Contain("duo:FistBump"));
            Assert.That(interactions.Select(i => i.Id), Does.Contain("duo:OfferItem"));
            Assert.That(interactions.Select(i => i.Id), Does.Contain("duo:RockPaperScissors:Rock"));
        });
    }
}
