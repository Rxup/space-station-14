using System.Linq;
using System.Text.Json;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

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
}
