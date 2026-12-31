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
                Assert.That(Server.EntMan.GetComponent<InventoryComponent>(mob).SpeciesId, Is.EqualTo("reptilian"),
                    "Shark should keep speciesId reptilian so helmets and hardsuits keep their existing reptilian visuals.");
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
}
