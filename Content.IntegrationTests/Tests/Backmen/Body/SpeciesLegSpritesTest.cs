using Content.Client.Inventory;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Backmen.Body;

[TestFixture]
public sealed class SpeciesLegSpritesTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [TestCase("MobReptilian", "Corvax/Mobs/Species/Reptilian/parts.rsi")]
    [TestCase("MobVulpkanin", "Mobs/Species/Vulpkanin/parts.rsi")]
    [TestCase("MobPlaf", "_ADT/Mobs/Shark/parts.rsi")]
    public async Task LegLayersUseExpectedSprites(string mobPrototype, string expectedRsi)
    {
        var map = await Pair.CreateTestMap();
        NetEntity netMob = default;

        await Server.WaitAssertion(() =>
        {
            var mob = Server.EntMan.SpawnEntity(mobPrototype, map.MapCoords);
            netMob = Server.EntMan.GetNetEntity(mob);
        });

        await Pair.RunTicksSync(15);

        if (mobPrototype == "MobPlaf")
        {
            await Server.WaitAssertion(() =>
            {
                var mob = Server.EntMan.GetEntity(netMob);
                Assert.That(Server.EntMan.GetComponent<InventoryComponent>(mob).SpeciesId, Is.EqualTo("human"),
                    "Shark should keep human base clothing; only the head slot resolves reptilian helmet sprites.");
            });
        }

        await Client.WaitAssertion(() =>
        {
            var entMan = Client.EntMan;
            var mob = entMan.GetEntity(netMob);

            Assert.That(entMan.TryGetComponent(mob, out SpriteComponent? sprite), Is.True,
                $"{mobPrototype} should have a sprite.");

            var spriteSys = entMan.System<SpriteSystem>();
            var layers = new (HumanoidVisualLayers Layer, string State)[]
            {
                (HumanoidVisualLayers.LLeg, "l_leg"),
                (HumanoidVisualLayers.RLeg, "r_leg"),
                (HumanoidVisualLayers.LFoot, "l_foot"),
                (HumanoidVisualLayers.RFoot, "r_foot"),
            };

            foreach (var (layerKey, state) in layers)
            {
                Assert.That(spriteSys.LayerMapTryGet((mob, sprite), layerKey, out var index, false), Is.True,
                    $"{mobPrototype} should have a {layerKey} layer.");

                var layer = sprite![index];
                Assert.That(layer.RsiState.Name, Is.EqualTo(state),
                    $"{mobPrototype} {layerKey} should display state {state}.");
                Assert.That(layer.ActualRsi, Is.Not.Null,
                    $"{mobPrototype} {layerKey} should resolve its RSI.");
                Assert.That(layer.ActualRsi!.Path.ToString(), Does.EndWith(expectedRsi),
                    $"{mobPrototype} {layerKey} should use the digitigrade RSI.");
            }
        });
    }

    [Test]
    public async Task ReptilianClothingGetsDigitigradeDisplacement()
    {
        var map = await Pair.CreateTestMap();
        NetEntity netReptilian = default;
        NetEntity netHuman = default;

        await Server.WaitAssertion(() =>
        {
            var inventory = Server.System<InventorySystem>();
            var reptilian = Server.EntMan.SpawnEntity("MobReptilian", map.MapCoords);
            netReptilian = Server.EntMan.GetNetEntity(reptilian);
            var human = Server.EntMan.SpawnEntity("MobHuman", map.MapCoords);
            netHuman = Server.EntMan.GetNetEntity(human);

            foreach (var mob in new[] { reptilian, human })
            {
                var jumpsuit = Server.EntMan.SpawnEntity("ClothingUniformJumpsuitCaptain", map.MapCoords);
                Assert.That(inventory.TryEquip(mob, jumpsuit, "jumpsuit"), Is.True,
                    "Failed to equip the captain's jumpsuit.");

                var shoes = Server.EntMan.SpawnEntity("ClothingShoesBootsLaceup", map.MapCoords);
                Assert.That(inventory.TryEquip(mob, shoes, "shoes"), Is.True,
                    "Failed to equip the laceup shoes.");
            }
        });

        await Pair.RunTicksSync(15);

        await Client.WaitAssertion(() =>
        {
            var reptilianSlots = Client.EntMan.GetComponent<InventorySlotsComponent>(
                Client.EntMan.GetEntity(netReptilian));
            Assert.That(reptilianSlots.VisualLayerKeys["jumpsuit"], Does.Contain("jumpsuit-0-displacement"),
                "The reptilian jumpsuit layer should get the digitigrade displacement map.");
            Assert.That(reptilianSlots.VisualLayerKeys["shoes"], Does.Contain("shoes-0-displacement"),
                "The reptilian shoes layer should get the digitigrade displacement map.");

            var humanSlots = Client.EntMan.GetComponent<InventorySlotsComponent>(
                Client.EntMan.GetEntity(netHuman));
            Assert.That(humanSlots.VisualLayerKeys["jumpsuit"], Does.Not.Contain("jumpsuit-0-displacement"),
                "Humans should render the jumpsuit without a digitigrade displacement map.");
            Assert.That(humanSlots.VisualLayerKeys["shoes"], Does.Not.Contain("shoes-0-displacement"),
                "Humans should render the shoes without a digitigrade displacement map.");
        });
    }
}
