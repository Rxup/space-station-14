using System.Collections.Generic;
using System.Linq;
using Content.Client.Inventory;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Backmen.Body;

[TestFixture]
public sealed class SharkHardsuitHelmetTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestCase("MobPlaf", "ClothingHeadHelmetHardsuitSecurity", "off-equipped-HELMET-reptilian")]
    [TestCase("MobPlaf", "ClothingHeadHelmetHardsuitSyndie", "off-equipped-HELMET-reptilian")]
    [TestCase("MobPlaf", "ClothingHeadHelmetHardsuitSyndieElite", "off-equipped-HELMET-reptilian")]
    [TestCase("MobPlaf", "ClothingHeadHelmetHardsuitAtmos", "equipped-head-reptilian")]
    [TestCase("MobHuman", "ClothingHeadHelmetHardsuitSecurity", "off-equipped-HELMET")]
    [TestCase("MobHuman", "ClothingHeadHelmetHardsuitAtmos", "equipped-head")]
    public async Task HardsuitHelmetsUseExpectedSpeciesVisuals(
        string mobPrototype,
        string helmetPrototype,
        string expectedState)
    {
        var map = await Pair.CreateTestMap();
        NetEntity netMob = default;

        await Server.WaitAssertion(() =>
        {
            var mob = Server.EntMan.SpawnEntity(mobPrototype, map.MapCoords);
            netMob = Server.EntMan.GetNetEntity(mob);
            var helmet = Server.EntMan.SpawnEntity(helmetPrototype, map.MapCoords);
            var inventory = Server.System<InventorySystem>();

            Assert.That(inventory.TryEquip(mob, helmet, "head"), Is.True,
                $"Failed to equip {helmetPrototype} on {mobPrototype}.");
        });

        await Pair.RunTicksSync(15);

        await Client.WaitAssertion(() =>
        {
            var mob = Client.EntMan.GetEntity(netMob);
            var inventorySlots = Client.EntMan.GetComponent<InventorySlotsComponent>(mob);
            Assert.That(inventorySlots.VisualLayerKeys.TryGetValue("head", out var keys), Is.True,
                "The equipped helmet should create head visual layers.");

            var sprite = Client.EntMan.GetComponent<SpriteComponent>(mob);
            var spriteSystem = Client.EntMan.System<SpriteSystem>();
            var states = new List<string>();
            foreach (var key in keys!)
            {
                if (spriteSystem.TryGetLayer((mob, sprite), key, out var layer, false))
                    states.Add(layer!.State.ToString());
            }

            Assert.That(states, Does.Contain(expectedState),
                $"{mobPrototype} with {helmetPrototype} should draw {expectedState}, got: {string.Join(", ", states)}");
        });
    }

    [TestCase("MobPlaf", "ClothingOuterHardsuitSecurity", "equipped-OUTERCLOTHING")]
    [TestCase("MobHuman", "ClothingOuterHardsuitSecurity", "equipped-OUTERCLOTHING")]
    public async Task HardsuitBodiesDoNotUseReptilianLegStatesForSharks(
        string mobPrototype,
        string hardsuitPrototype,
        string expectedState)
    {
        var map = await Pair.CreateTestMap();
        NetEntity netMob = default;

        await Server.WaitAssertion(() =>
        {
            var mob = Server.EntMan.SpawnEntity(mobPrototype, map.MapCoords);
            netMob = Server.EntMan.GetNetEntity(mob);
            var hardsuit = Server.EntMan.SpawnEntity(hardsuitPrototype, map.MapCoords);
            var inventory = Server.System<InventorySystem>();

            Assert.That(inventory.TryEquip(mob, hardsuit, "outerClothing"), Is.True,
                $"Failed to equip {hardsuitPrototype} on {mobPrototype}.");
        });

        await Pair.RunTicksSync(15);

        await Client.WaitAssertion(() =>
        {
            var mob = Client.EntMan.GetEntity(netMob);
            var inventorySlots = Client.EntMan.GetComponent<InventorySlotsComponent>(mob);
            Assert.That(inventorySlots.VisualLayerKeys.TryGetValue("outerClothing", out var keys), Is.True,
                "The equipped hardsuit should create outerClothing visual layers.");

            var sprite = Client.EntMan.GetComponent<SpriteComponent>(mob);
            var spriteSystem = Client.EntMan.System<SpriteSystem>();
            var states = new List<string>();
            foreach (var key in keys!)
            {
                if (spriteSystem.TryGetLayer((mob, sprite), key, out var layer, false))
                    states.Add(layer!.State.ToString());
            }

            Assert.That(states, Does.Contain(expectedState),
                $"{mobPrototype} with {hardsuitPrototype} should draw {expectedState}, got: {string.Join(", ", states)}");
            Assert.That(states.Any(state => state.EndsWith("-reptilian")), Is.False,
                $"{mobPrototype} with {hardsuitPrototype} must not draw reptilian body sprites.");
        });
    }
}
