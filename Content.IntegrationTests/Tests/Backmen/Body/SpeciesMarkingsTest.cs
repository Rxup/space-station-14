using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Body;
using Content.Shared.DisplacementMap;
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
            Assert.That(chest.Layers, Does.Contain(HumanoidVisualLayers.Tail));
            Assert.That(data.TryGetValue("Head", out var head), Is.True);
            Assert.That(head.Group, Is.EqualTo(new ProtoId<MarkingsGroupPrototype>("Oni")));
            Assert.That(head.Layers, Does.Contain(HumanoidVisualLayers.HeadTop));

            var group = Server.ProtoMan.Index<MarkingsGroupPrototype>("Oni");
            var tailLimit = group.Limits[HumanoidVisualLayers.Tail];
            Assert.That(tailLimit.Limit, Is.EqualTo(1));
            Assert.That(tailLimit.Required, Is.False);

            var tails = markingManager.MarkingsByLayerAndGroupAndSex(
                HumanoidVisualLayers.Tail,
                chest.Group,
                Sex.Male);
            Assert.That(tails.Keys, Does.Contain("TailTentacle"));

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
    public async Task LegacyDemonTailColorsAreMigrated()
    {
        await Server.WaitAssertion(() =>
        {
            var markingManager = Server.ResolveDependency<MarkingManager>();
            var markings = new Dictionary<HumanoidVisualLayers, List<Marking>>
            {
                [HumanoidVisualLayers.Tail] = [new Marking("DemomTail1", new[] { Color.Red })],
            };

            markingManager.EnsureValidColors(markings, Color.Blue);

            Assert.That(markings[HumanoidVisualLayers.Tail][0].MarkingColors.ToArray(),
                Is.EqualTo(new[] { Color.Blue, Color.Red }),
                "Old single-color demon tails should keep their saved color as the overlay and use the skin color for the new base layer.");
        });
    }

    [Test]
    public async Task LegacyVulpkaninColorsAreMigrated()
    {
        await Server.WaitAssertion(() =>
        {
            var markingManager = Server.ResolveDependency<MarkingManager>();
            var red = Color.Red;
            var green = Color.Green;
            var blue = Color.Blue;
            var yellow = Color.Yellow;

            var cases = new (string Id, Color[] Old, Color[] Expected)[]
            {
                ("VulpEarCoyote", [red, green], [red]),
                ("VulpEarFade", [red, green, blue], [red, green]),
                ("VulpEarFox", [red, green], [red, red, green]),
                ("VulpEarSharp", [red, green, blue], [red, green]),
                ("VulpEarShock", [red, green], [red]),
                ("VulpSnout", [red], [red, red]),
                ("VulpSnoutMask", [red], [red, red]),
                ("VulpSnoutVulpine", [red], [red, red]),
                ("VulpTailFennec", [red, green], [red]),
                ("VulpTailFluffy", [red, green], [red]),
                ("VulpTailHusky", [red, green, blue], [green, blue]),
            };

            foreach (var (id, old, expected) in cases)
            {
                var markings = new Dictionary<HumanoidVisualLayers, List<Marking>>
                {
                    [HumanoidVisualLayers.HeadTop] = [new Marking(id, old)],
                };

                markingManager.EnsureValidColors(markings, Color.Yellow);

                Assert.That(markings[HumanoidVisualLayers.HeadTop][0].MarkingColors.ToArray(),
                    Is.EqualTo(expected),
                    $"{id} should keep its saved colors when its layer count changes.");
            }

            foreach (var id in new[] { "VulpSnoutNose", "VulpPointsFeet" })
            {
                var markings = new Dictionary<HumanoidVisualLayers, List<Marking>>
                {
                    [HumanoidVisualLayers.Snout] = [new Marking(id, new[] { red })],
                };

                markingManager.EnsureValidColors(markings, Color.Yellow);

                Assert.That(markings[HumanoidVisualLayers.Snout][0].MarkingColors.ToArray(),
                    Is.EqualTo(new[] { red }),
                    $"{id} should not be changed when its color count still matches its layers.");
            }
        });
    }

    [Test]
    public async Task SkinMatchedHairDropsGradient()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var visualBody = Server.System<SharedVisualBodySystem>();
            var mob = Server.EntMan.SpawnEntity("MobSlimePerson", map.MapCoords);

            var hair = new Marking("HumanHairAfro", new[] { Color.White })
            {
                HairGradient = new HairGradientData
                {
                    Enabled = true,
                    Roots = Color.Red,
                    Tips = Color.Blue,
                },
            };

            visualBody.ApplyMarkings(mob, new()
            {
                ["Head"] = new()
                {
                    [HumanoidVisualLayers.Hair] = new() { hair },
                },
            });

            Assert.That(visualBody.TryGatherMarkingsData(mob, null, out _, out _, out var applied), Is.True);

            var found = false;
            foreach (var organMarkings in applied!.Values)
            {
                if (!organMarkings.TryGetValue(HumanoidVisualLayers.Hair, out var markings))
                    continue;

                foreach (var appliedMarking in markings)
                {
                    if (appliedMarking.MarkingId != "HumanHairAfro")
                        continue;

                    found = true;
                    Assert.That(appliedMarking.HairGradient, Is.Null,
                        "Skin-matched hair should ignore the gradient and keep the forced skin color.");
                }
            }

            Assert.That(found, Is.True, "The hair marking should have been applied to the slime person.");
            Server.EntMan.DeleteEntity(mob);
        });
    }

    [Test]
    public async Task ReptilianUsesDigitigradeClothingDisplacements()
    {
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ProtoMan.Index<EntityPrototype>("AppearanceReptilian");
            var componentFactory = Server.ResolveDependency<IComponentFactory>();

            Assert.That(prototype.TryGetComponent<InventoryComponent>(out var inventory, componentFactory), Is.True);
            Assert.That(inventory!.SpeciesId, Is.EqualTo("reptilian"));

            AssertDisplacement(inventory.Displacements, "jumpsuit", "jumpsuit");
            AssertDisplacement(inventory.Displacements, "shoes", "shoes");
            AssertDisplacement(inventory.FemaleDisplacements, "jumpsuit", "jumpsuit-female");
            AssertDisplacement(inventory.FemaleDisplacements, "shoes", "shoes");
        });

        static void AssertDisplacement(
            Dictionary<string, DisplacementData> displacements,
            string slot,
            string expectedState)
        {
            Assert.That(displacements.TryGetValue(slot, out var displacement), Is.True,
                $"Reptilian should warp the {slot} clothing layer to fit digitigrade legs.");
            Assert.That(displacement!.SizeMaps.TryGetValue(32, out var layer), Is.True,
                $"Reptilian {slot} displacement should have a 32px map.");
            Assert.That(layer!.RsiPath, Is.EqualTo("Corvax/Mobs/Species/displacement.rsi"));
            Assert.That(layer.State, Is.EqualTo(expectedState));
        }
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

            Assert.That(inventory.Displacements.Keys, Does.Not.Contain("jumpsuit"),
                "Sharks must not use the reptilian digitigrade jumpsuit displacement.");
            Assert.That(inventory.Displacements.Keys, Does.Not.Contain("shoes"),
                "Sharks must not use the reptilian digitigrade shoe displacement.");
            Assert.That(inventory.FemaleDisplacements.Keys, Does.Not.Contain("shoes"));
            Assert.That(inventory.FemaleDisplacements["jumpsuit"].SizeMaps[32].RsiPath,
                Is.EqualTo("Mobs/Species/Human/displacement.rsi"),
                "Shark female jumpsuits should keep the human body-shape displacement.");

            var shark = Server.EntMan.SpawnAtPosition("MobPlaf", map.GridCoords);
            var runtimeInventory = Server.EntMan.GetComponent<InventoryComponent>(shark);
            Assert.That(runtimeInventory.SpeciesId, Is.EqualTo("human"),
                "Spawned shark inventory should keep the human species id for non-helmet clothing at runtime.");
            Server.EntMan.DeleteEntity(shark);
        });
    }
}
