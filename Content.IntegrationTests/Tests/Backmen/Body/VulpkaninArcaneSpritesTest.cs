using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Content.Client.Inventory;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Body;
using Content.Shared.DisplacementMap;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Inventory;
using Robust.Client.Graphics;
using Robust.Client.GameObjects;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.IntegrationTests.Tests.Backmen.Body;

[TestFixture]
public sealed class VulpkaninArcaneSpritesTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task VulpkaninUsesPortedBodyAndMarkingSprites()
    {
        var map = await Pair.CreateTestMap();
        NetEntity netMob = default;

        await Server.WaitAssertion(() =>
        {
            var markingGroup = Server.ProtoMan.Index<MarkingsGroupPrototype>("Vulpkanin");
            Assert.That(markingGroup.Limits[HumanoidVisualLayers.HeadTop].Limit, Is.EqualTo(3));
            Assert.That(markingGroup.Limits[HumanoidVisualLayers.LHand].Limit, Is.EqualTo(3));
            Assert.That(markingGroup.Limits[HumanoidVisualLayers.RHand].Limit, Is.EqualTo(3));
            Assert.That(markingGroup.Limits[HumanoidVisualLayers.Tail].Default
                .Any(id => id.Id == "VulpTail"), Is.True,
                "Vulpkanin's default tail should be the Arcane VulpTail marking.");

            AssertMarking("VulpTail", HumanoidVisualLayers.Tail,
                "_Arcane/Mobs/Customization/Vulpkanin/tail_markings.rsi", "vulp");
            AssertMarking("VulpEarWolf", HumanoidVisualLayers.HeadTop,
                "_DV/Mobs/Customization/Vulpkanin/ear_markings.rsi", "wolf");
            AssertMarking("VulpSnoutBlaze", HumanoidVisualLayers.SnoutCover,
                "_DV/Mobs/Customization/Vulpkanin/head_markings.rsi", "blaze");

            // Local-only markings must stay available.
            Assert.That(Server.ProtoMan.HasIndex<MarkingPrototype>("VulpTailVulp"), Is.True);
            Assert.That(Server.ProtoMan.HasIndex<MarkingPrototype>("VulpSnoutTop"), Is.True);

            var mob = Server.EntMan.SpawnEntity("MobVulpkanin", map.MapCoords);
            netMob = Server.EntMan.GetNetEntity(mob);
        });

        await Pair.RunTicksSync(15);

        await Client.WaitAssertion(() =>
        {
            var mob = Client.EntMan.GetEntity(netMob);
            var sprite = Client.EntMan.GetComponent<SpriteComponent>(mob);
            var spriteSystem = Client.EntMan.System<SpriteSystem>();

            AssertVulpkaninLayer(mob, sprite, spriteSystem, HumanoidVisualLayers.Head,
                new[] { "head_m", "head_f" });
            AssertVulpkaninLayer(mob, sprite, spriteSystem, HumanoidVisualLayers.Chest,
                new[] { "torso_m", "torso_f" });
            AssertVulpkaninLayer(mob, sprite, spriteSystem, HumanoidVisualLayers.LArm, new[] { "l_arm" });
            AssertVulpkaninLayer(mob, sprite, spriteSystem, HumanoidVisualLayers.RArm, new[] { "r_arm" });
            AssertVulpkaninLayer(mob, sprite, spriteSystem, HumanoidVisualLayers.LHand, new[] { "l_hand" });
            AssertVulpkaninLayer(mob, sprite, spriteSystem, HumanoidVisualLayers.RHand, new[] { "r_hand" });
            AssertVulpkaninLayer(mob, sprite, spriteSystem, HumanoidVisualLayers.LLeg, new[] { "l_leg" });
            AssertVulpkaninLayer(mob, sprite, spriteSystem, HumanoidVisualLayers.RLeg, new[] { "r_leg" });
            AssertVulpkaninLayer(mob, sprite, spriteSystem, HumanoidVisualLayers.LFoot, new[] { "l_foot" });
            AssertVulpkaninLayer(mob, sprite, spriteSystem, HumanoidVisualLayers.RFoot, new[] { "r_foot" });
        });

        void AssertMarking(string id, HumanoidVisualLayers layer, string expectedRsi, string expectedState)
        {
            var marking = Server.ProtoMan.Index<MarkingPrototype>(id);
            Assert.That(marking.BodyPart, Is.EqualTo(layer));
            var sprite = marking.Sprites.OfType<SpriteSpecifier.Rsi>().First();
            Assert.That(sprite.RsiPath.ToString(), Is.EqualTo(expectedRsi));
            Assert.That(sprite.RsiState, Is.EqualTo(expectedState));
        }

        static void AssertVulpkaninLayer(
            EntityUid mob,
            SpriteComponent sprite,
            SpriteSystem spriteSystem,
            HumanoidVisualLayers layerKey,
            string[] allowedStates)
        {
            Assert.That(spriteSystem.LayerMapTryGet((mob, sprite), layerKey, out var index, false), Is.True,
                $"Vulpkanin should have a {layerKey} layer.");

            var layer = sprite[index];
            Assert.That(allowedStates, Does.Contain(layer.RsiState.Name),
                $"Vulpkanin {layerKey} should use one of {string.Join(", ", allowedStates)}.");
            Assert.That(layer.ActualRsi, Is.Not.Null, $"Vulpkanin {layerKey} has no RSI.");
            Assert.That(layer.ActualRsi!.Path.ToString(), Does.EndWith("Mobs/Species/Vulpkanin/parts.rsi"));
        }
    }

    [Test]
    public async Task VulpkaninUsesDigitigradeClothingDisplacements()
    {
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ProtoMan.Index<EntityPrototype>("AppearanceVulpkanin");
            var componentFactory = Server.ResolveDependency<IComponentFactory>();

            Assert.That(prototype.TryGetComponent<InventoryComponent>(out var inventory, componentFactory), Is.True);
            Assert.That(inventory!.SpeciesId, Is.EqualTo("vulpkanin"));

            AssertDisplacement(inventory.Displacements, "jumpsuit", "Corvax/Mobs/Species/displacement.rsi", "jumpsuit");
            AssertDisplacement(inventory.Displacements, "shoes", "Corvax/Mobs/Species/displacement.rsi", "shoes");
            AssertDisplacement(inventory.Displacements, "outerClothing", "Corvax/Mobs/Species/displacement.rsi", "outerclothing");

            AssertDisplacement(inventory.FemaleDisplacements, "jumpsuit", "Corvax/Mobs/Species/displacement.rsi", "jumpsuit-female");
            AssertDisplacement(inventory.FemaleDisplacements, "shoes", "Corvax/Mobs/Species/displacement.rsi", "shoes");
            AssertDisplacement(inventory.FemaleDisplacements, "outerClothing", "Corvax/Mobs/Species/displacement.rsi", "outerclothing");

            // Female displacement maps replace the default dictionary for every slot,
            // so the non-digitigrade Vulpkanin maps have to stay available for both sexes.
            foreach (var (slot, state) in new (string, string)[]
                     {
                         ("back", "back"),
                         ("gloves", "hand"),
                         ("head", "head"),
                         ("neck", "neck"),
                         ("eyes", "eyes"),
                         ("belt", "belt"),
                     })
            {
                AssertDisplacement(inventory.FemaleDisplacements, slot, "Mobs/Species/Vulpkanin/displacement.rsi", state);
            }

            AssertDisplacement(inventory.FemaleDisplacements, "socks", "Backmen/Mobs/Species/displacement.rsi", "socks-vulpkanin");
        });

        static void AssertDisplacement(
            Dictionary<string, DisplacementData> displacements,
            string slot,
            string expectedRsi,
            string expectedState)
        {
            Assert.That(displacements.TryGetValue(slot, out var displacement), Is.True,
                $"Vulpkanin should have a displacement map for the {slot} slot.");
            Assert.That(displacement!.SizeMaps.TryGetValue(32, out var layer), Is.True,
                $"Vulpkanin {slot} displacement should have a 32px map.");
            Assert.That(layer!.RsiPath, Is.EqualTo(expectedRsi));
            Assert.That(layer.State, Is.EqualTo(expectedState));
        }
    }

    [Test]
    public async Task VulpkaninClothingGetsDigitigradeDisplacement()
    {
        var map = await Pair.CreateTestMap();
        NetEntity netMale = default;
        NetEntity netFemale = default;

        await Server.WaitAssertion(() =>
        {
            var male = Server.EntMan.SpawnEntity("MobVulpkanin", map.MapCoords);
            var female = Server.EntMan.SpawnEntity("MobVulpkanin", map.MapCoords);
            Server.System<HumanoidProfileSystem>().SetSex(female, Sex.Female);
            netMale = Server.EntMan.GetNetEntity(male);
            netFemale = Server.EntMan.GetNetEntity(female);
        });

        await Pair.RunTicksSync(15);

        await Server.WaitAssertion(() =>
        {
            var inventory = Server.System<InventorySystem>();
            foreach (var netMob in new[] { netMale, netFemale })
            {
                var mob = Server.EntMan.GetEntity(netMob);
                foreach (var (itemPrototype, slot) in new[]
                         {
                             ("ClothingUniformJumpsuitCaptain", "jumpsuit"),
                             ("ClothingShoesBootsLaceup", "shoes"),
                             ("ClothingOuterHardsuitBasic", "outerClothing"),
                         })
                {
                    var item = Server.EntMan.SpawnEntity(itemPrototype, map.MapCoords);
                    Assert.That(inventory.TryEquip(mob, item, slot), Is.True,
                        $"Failed to equip {itemPrototype} on Vulpkanin.");
                }
            }
        });

        await Pair.RunTicksSync(15);

        await Client.WaitAssertion(() =>
        {
            AssertDisplacements(netMale, female: false);
            AssertDisplacements(netFemale, female: true);
        });

        void AssertDisplacements(NetEntity netMob, bool female)
        {
            var mob = Client.EntMan.GetEntity(netMob);
            if (female)
            {
                Assert.That(Client.EntMan.GetComponent<HumanoidProfileComponent>(mob).Sex,
                    Is.EqualTo(Sex.Female));
            }

            var slots = Client.EntMan.GetComponent<InventorySlotsComponent>(mob);
            var sprite = Client.EntMan.GetComponent<SpriteComponent>(mob);
            var spriteSystem = Client.EntMan.System<SpriteSystem>();

            foreach (var (slot, state) in new[]
                     {
                         ("jumpsuit", female ? "jumpsuit-female" : "jumpsuit"),
                         ("shoes", "shoes"),
                         ("outerClothing", "outerclothing"),
                     })
            {
                var key = $"{slot}-0-displacement";
                Assert.That(slots.VisualLayerKeys[slot], Does.Contain(key),
                    $"Vulpkanin {slot} should receive the digitigrade displacement layer.");
                Assert.That(spriteSystem.LayerMapTryGet((mob, sprite), key, out var index, false), Is.True,
                    $"Vulpkanin {slot} displacement layer should be mapped on the sprite.");
                var layer = sprite[index];
                Assert.That(layer.RsiState.Name, Is.EqualTo(state),
                    $"Vulpkanin {slot} should use displacement state {state}.");
                Assert.That(layer.ActualRsi, Is.Not.Null);
                Assert.That(layer.ActualRsi!.Path.ToString(),
                    Does.EndWith("Corvax/Mobs/Species/displacement.rsi"));
            }
        }
    }

    [Test]
    public async Task ArcaneTailSpritesDoNotDrawFromTheFront()
    {
        await Server.WaitAssertion(() =>
        {
            var resources = Server.ResolveDependency<IResourceManager>();
            var root = new ResPath("/Textures/_Arcane/Mobs/Customization/Vulpkanin/tail_markings.rsi");
            using var metaStream = resources.ContentFileRead(root / "meta.json");
            using var meta = JsonDocument.Parse(metaStream);
            var size = meta.RootElement.GetProperty("size");
            var frameWidth = size.GetProperty("x").GetInt32();
            var frameHeight = size.GetProperty("y").GetInt32();

            foreach (var state in meta.RootElement.GetProperty("states").EnumerateArray())
            {
                var name = state.GetProperty("name").GetString()!;
                var directions = state.TryGetProperty("directions", out var dirElement) ? dirElement.GetInt32() : 1;
                if (directions != 4)
                    continue;

                var frames = 1;
                if (state.TryGetProperty("delays", out var delays))
                    frames = delays.EnumerateArray().First().GetArrayLength();

                using var png = resources.ContentFileRead(root / (name + ".png"));
                using var image = Image.Load<Rgba32>(png);
                var columns = image.Width / frameWidth;

                for (var frame = 0; frame < frames; frame++)
                {
                    var cellX = (frame % columns) * frameWidth;
                    var cellY = (frame / columns) * frameHeight;
                    for (var y = 0; y < frameHeight; y++)
                    {
                        for (var x = 0; x < frameWidth; x++)
                        {
                            Assert.That(image[cellX + x, cellY + y].A, Is.EqualTo(0),
                                $"{name} frame {frame} draws pixels in the south-facing view.");
                        }
                    }
                }
            }
        });
    }

    [Test]
    public async Task VulpkaninHairGradientAppliesShaderAndSyncs()
    {
        var map = await Pair.CreateTestMap();
        NetEntity netMob = default;
        string layerId = default!;

        await Server.WaitAssertion(() =>
        {
            var hairProto = Server.ProtoMan.EnumeratePrototypes<MarkingPrototype>()
                .First(proto => proto.ID.StartsWith("Vulp") &&
                                proto.BodyPart == HumanoidVisualLayers.Hair &&
                                proto.Sprites.Count > 0);
            var rsi = (SpriteSpecifier.Rsi) hairProto.Sprites[0];
            layerId = $"{hairProto.ID}-{rsi.RsiState}";

            var marking = new Marking(hairProto.ID, Enumerable.Repeat(Color.White, hairProto.Sprites.Count))
            {
                HairGradient = new HairGradientData
                {
                    Enabled = true,
                    Roots = Color.Red,
                    Tips = Color.Blue,
                    Style = HairGradientStyle.Split,
                    Offset = 0.75f,
                },
            };

            var mob = Server.EntMan.SpawnEntity("MobVulpkanin", map.MapCoords);
            netMob = Server.EntMan.GetNetEntity(mob);
            ApplyHair(mob, marking);
        });

        await Pair.RunTicksSync(15);

        await Client.WaitAssertion(() =>
        {
            var mob = Client.EntMan.GetEntity(netMob);
            var sprite = Client.EntMan.GetComponent<SpriteComponent>(mob);
            var spriteSystem = Client.EntMan.System<SpriteSystem>();

            Assert.That(spriteSystem.LayerMapTryGet((mob, sprite), layerId, out var index, false), Is.True,
                "The Vulpkanin hair layer should exist.");
            var layer = (SpriteComponent.Layer) sprite[index];
            Assert.That(layer.Shader, Is.Not.Null, "An enabled hair gradient should attach a shader.");
            Assert.That(layer.ShaderPrototype, Is.EqualTo(new ProtoId<ShaderPrototype>("ArcaneHairGradient")));
        });

        await Server.WaitAssertion(() =>
        {
            var mob = Server.EntMan.GetEntity(netMob);
            var hairProto = Server.ProtoMan.EnumeratePrototypes<MarkingPrototype>()
                .First(proto => $"{proto.ID}-{((SpriteSpecifier.Rsi) proto.Sprites[0]).RsiState}" == layerId);
            var marking = new Marking(hairProto.ID, Enumerable.Repeat(Color.White, hairProto.Sprites.Count))
            {
                HairGradient = new HairGradientData
                {
                    Enabled = false,
                    Roots = Color.Red,
                    Tips = Color.Blue,
                    Style = HairGradientStyle.Split,
                    Offset = 0.75f,
                },
            };
            ApplyHair(mob, marking);
        });

        await Pair.RunTicksSync(15);

        await Client.WaitAssertion(() =>
        {
            var mob = Client.EntMan.GetEntity(netMob);
            var sprite = Client.EntMan.GetComponent<SpriteComponent>(mob);
            var spriteSystem = Client.EntMan.System<SpriteSystem>();

            Assert.That(spriteSystem.LayerMapTryGet((mob, sprite), layerId, out var index, false), Is.True);
            Assert.That(((SpriteComponent.Layer) sprite[index]).Shader, Is.Null,
                "Disabling the hair gradient should remove the shader again.");
        });

        void ApplyHair(EntityUid mob, Marking marking)
        {
            Server.System<SharedVisualBodySystem>().ApplyMarkings(mob, new()
            {
                ["Head"] = new()
                {
                    [HumanoidVisualLayers.Hair] = new() { marking },
                },
            });
        }
    }

    [Test]
    public async Task VulpkaninDisplaceableHairKeepsGradientAndDisplacement()
    {
        var map = await Pair.CreateTestMap();
        NetEntity netMob = default;
        string layerId = default!;

        await Server.WaitAssertion(() =>
        {
            var hairProto = Server.ProtoMan.Index<MarkingPrototype>("HumanHairAfro");
            Assert.That(hairProto.CanBeDisplaced, Is.True,
                "HumanHairAfro should be displaced on Vulpkanin.");
            var rsi = (SpriteSpecifier.Rsi) hairProto.Sprites[0];
            layerId = $"{hairProto.ID}-{rsi.RsiState}";

            var marking = new Marking(hairProto.ID, Enumerable.Repeat(Color.White, hairProto.Sprites.Count))
            {
                HairGradient = new HairGradientData
                {
                    Enabled = true,
                    Roots = Color.Red,
                    Tips = Color.Blue,
                    Style = HairGradientStyle.Ombre,
                    Offset = 0.5f,
                },
            };

            var mob = Server.EntMan.SpawnEntity("MobVulpkanin", map.MapCoords);
            netMob = Server.EntMan.GetNetEntity(mob);
            Server.System<SharedVisualBodySystem>().ApplyMarkings(mob, new()
            {
                ["Head"] = new()
                {
                    [HumanoidVisualLayers.Hair] = new() { marking },
                },
            });
        });

        await Pair.RunTicksSync(15);

        await Client.WaitAssertion(() =>
        {
            var mob = Client.EntMan.GetEntity(netMob);
            var sprite = Client.EntMan.GetComponent<SpriteComponent>(mob);
            var spriteSystem = Client.EntMan.System<SpriteSystem>();

            Assert.That(spriteSystem.LayerMapTryGet((mob, sprite), layerId, out var index, false), Is.True,
                "The displaced hair layer should exist.");
            var layer = (SpriteComponent.Layer) sprite[index];
            Assert.That(layer.ShaderPrototype, Is.EqualTo(new ProtoId<ShaderPrototype>("ArcaneHairGradientDisplaced")),
                "Displaceable hair with an enabled gradient should use the combined shader.");
            Assert.That(layer.Shader, Is.Not.Null);
            Assert.That(spriteSystem.LayerMapTryGet((mob, sprite), $"{layerId}-displacement", out _, false), Is.True,
                "The hair displacement layer should remain alongside the gradient.");
        });
    }
}
