using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.Backmen.Body;

[TestFixture]
public sealed class SpeciesMarkingsTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public async Task OniExposesOniMarkings()
    {
        await Server.WaitAssertion(() =>
        {
            var markingManager = Server.ResolveDependency<MarkingManager>();
            var data = markingManager.GetMarkingData("Oni");

            Assert.That(data, Is.Not.Empty);
            Assert.That(data.TryGetValue("Chest", out var chest), Is.True);
            Assert.That(chest.Group, Is.EqualTo(new ProtoId<MarkingsGroupPrototype>("Oni")));
            Assert.That(chest.Layers, Does.Contain(HumanoidVisualLayers.Chest));
            Assert.That(data.TryGetValue("Head", out var head), Is.True);
            Assert.That(head.Group, Is.EqualTo(new ProtoId<MarkingsGroupPrototype>("Oni")));
            Assert.That(head.Layers, Does.Contain(HumanoidVisualLayers.HeadTop));

            var group = Server.ProtoMan.Index<MarkingsGroupPrototype>("Oni");
            foreach (var rawLayer in group.Limits.Keys)
            {
                var layer = (HumanoidVisualLayers) rawLayer;
                Assert.That(data.Values.Any(value =>
                    value.Group == new ProtoId<MarkingsGroupPrototype>("Oni")
                    && value.Layers.Contains(layer)), Is.True,
                    $"Oni has a limit for {layer}, but no Oni-group organ exposes that layer.");
            }

            var horns = markingManager.MarkingsByLayerAndGroupAndSex(
                HumanoidVisualLayers.HeadTop,
                head.Group,
                Sex.Male);
            Assert.That(horns.Keys, Does.Contain("OniHornSingleCurved"));
        });
    }

    [Test]
    public async Task DemonTailKeepsBaseSprite()
    {
        await Server.WaitAssertion(() =>
        {
            var markingManager = Server.ResolveDependency<MarkingManager>();
            var data = markingManager.GetMarkingData("Demon");
            Assert.That(data.TryGetValue("Chest", out var chest), Is.True);
            Assert.That(chest.Group, Is.EqualTo(new ProtoId<MarkingsGroupPrototype>("Demon")));
            Assert.That(chest.Layers, Does.Contain(HumanoidVisualLayers.Tail));

            var group = Server.ProtoMan.Index<MarkingsGroupPrototype>("Demon");
            var tailLimit = group.Limits[HumanoidVisualLayers.Tail];
            Assert.That(tailLimit.Required, Is.True);
            Assert.That(tailLimit.Default, Does.Contain(new ProtoId<MarkingPrototype>("DemonBaseTail")));

            foreach (var id in new[] { "DemomTail1", "DemomTailLong", "DemomTailUp" })
            {
                var marking = Server.ProtoMan.Index<MarkingPrototype>(id);
                Assert.That(marking.Sprites.OfType<SpriteSpecifier.Rsi>()
                    .Any(sprite => sprite.RsiState == "tail"), Is.True,
                    $"{id} must draw the base tail underneath its overlay.");
            }

            var markings = new Dictionary<HumanoidVisualLayers, List<Marking>>();
            markingManager.EnsureValidLimits(markings, "Demon", chest.Layers, Color.White, Color.White);
            Assert.That(markings.TryGetValue(HumanoidVisualLayers.Tail, out var tails), Is.True);
            Assert.That(tails!.Any(marking => marking.MarkingId == "DemonBaseTail"), Is.True);
        });
    }

    [Test]
    public async Task SharkKeepsHumanInventorySpeciesForBaseClothing()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ProtoMan.Index<EntityPrototype>("AppearanceShark");
            var componentFactory = Server.ResolveDependency<IComponentFactory>();

            Assert.That(prototype.TryGetComponent<InventoryComponent>(out var inventory, componentFactory), Is.True);
            Assert.That(inventory!.SpeciesId, Is.EqualTo("human"),
                "Shark base clothing must keep human visuals; only the head slot resolves reptilian helmet sprites.");

            var shark = Server.EntMan.SpawnAtPosition("MobPlaf", map.GridCoords);
            var runtimeInventory = Server.EntMan.GetComponent<InventoryComponent>(shark);
            Assert.That(runtimeInventory.SpeciesId, Is.EqualTo("human"),
                "The spawned shark inventory should keep the human species id for non-helmet clothing at runtime.");
            Server.EntMan.DeleteEntity(shark);
        });
    }
}
