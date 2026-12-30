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
    private static readonly ProtoId<EmotePrototype>[] GestureEmotes =
    {
        "Wave",
        "Nod",
        "Shrug",
        "Facepalm",
        "TapFoot",
        "Think",
        "SighRelief",
    };

    private static readonly ProtoId<DuoEmotePrototype> HighFive = "HighFive";
    private static readonly ProtoId<EmotePrototype> Facepalm = "Facepalm";
    private static readonly ProtoId<EmotePrototype> Nod = "Nod";
    private static readonly ProtoId<EmotePrototype> Shrug = "Shrug";
    private static readonly EntProtoId MobHuman = "MobHuman";
    private static readonly EntProtoId Paper = "Paper";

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

            foreach (var id in GestureEmotes)
            {
                Assert.That(protoMan.HasIndex(id), Is.True, $"Missing gesture emote {id}");
            }

            Assert.That(protoMan.HasIndex(HighFive), Is.True);
            Assert.That(protoMan.Index(Facepalm).Category, Is.EqualTo(EmoteCategory.Hands));
            Assert.That(protoMan.Index(Nod).Category, Is.EqualTo(EmoteCategory.Face));
            Assert.That(protoMan.Index(Shrug).Category, Is.EqualTo(EmoteCategory.Body));

            var left = entMan.SpawnAtPosition(MobHuman, testMap.GridCoords);
            var right = entMan.SpawnAtPosition(MobHuman, testMap.GridCoords.Offset(Vector2.UnitX));
            var hands = entMan.System<SharedHandsSystem>();
            Assert.That(hands.CountFreeHands(left), Is.GreaterThan(0));
            var item = entMan.SpawnAtPosition(Paper, testMap.GridCoords);
            Assert.That(hands.TryPickupAnyHand(left, item), Is.True);

            var interactions = entMan.System<EmoteInteractionsSystem>().GetInteractions(left, right);
            Assert.That(interactions.Select(i => i.Id), Does.Contain("slap"));
            Assert.That(interactions.Select(i => i.Id), Does.Contain("duo:HighFive"));
            Assert.That(interactions.Select(i => i.Id), Does.Contain("duo:FistBump"));
            Assert.That(interactions.Select(i => i.Id), Does.Not.Contain("duo:OfferItem"),
                "Handing an item over must not be offered in the interaction wheel.");
            Assert.That(interactions.Select(i => i.Id), Does.Contain("duo:RockPaperScissors:Rock"));
        });
    }
}
