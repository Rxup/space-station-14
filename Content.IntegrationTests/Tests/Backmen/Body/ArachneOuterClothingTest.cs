using Content.IntegrationTests.Fixtures;
using Content.Shared.Inventory;

namespace Content.IntegrationTests.Tests.Backmen.Body;

[TestFixture]
public sealed class ArachneOuterClothingTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
    };

    [Test]
    public async Task OuterClothingAllowsClothesButBlocksSpacesuits()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var inventory = entMan.System<InventorySystem>();
            var arachne = entMan.SpawnAtPosition("MobArachneClassic", map.GridCoords);

            foreach (var proto in new[] { "ClothingOuterCoatBomber", "ClothingOuterPoncho", "ClothingOuterArmorBasic" })
            {
                var item = entMan.SpawnAtPosition(proto, map.GridCoords);
                Assert.That(inventory.CanEquip(arachne, item, "outerClothing", out var reason), Is.True,
                    $"{proto} should be wearable by an arachne: {reason}");
            }

            foreach (var proto in new[] { "ClothingOuterHardsuitBasic", "ClothingOuterHardsuitEVA" })
            {
                var item = entMan.SpawnAtPosition(proto, map.GridCoords);
                Assert.That(inventory.CanEquip(arachne, item, "outerClothing", out _), Is.False,
                    $"{proto} must remain blocked for an arachne.");
            }
        });
    }
}
