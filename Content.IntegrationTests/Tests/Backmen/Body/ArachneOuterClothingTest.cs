using Content.IntegrationTests.Fixtures;
using Content.Shared.Inventory;
using Content.Shared.Tag;

namespace Content.IntegrationTests.Tests.Backmen.Body;

[TestFixture]
public sealed class ArachneOuterClothingTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
    };

    [Test]
    public async Task OuterClothingAllowsJacketsButBlocksOtherOuterwear()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var inventory = entMan.System<InventorySystem>();
            var tags = entMan.System<TagSystem>();
            var arachne = entMan.SpawnAtPosition("MobArachneClassic", map.GridCoords);

            foreach (var proto in new[]
                     {
                         "ClothingOuterCoatBomber",
                         "ClothingOuterCoatHOP",
                         "ClothingOuterJacketChef",
                         "ClothingOuterAerostaticBomberJacket",
                         "ClothingOuterAtmosianBomberJacket",
                         "ClothingOuterCoatSpaceAsshole",
                         "ClothingOuterWinterCoat",
                         "ClothingOuterWinterColorRed",
                         "ClothingOuterWinterHoS",
                         "ClothingOuterCoatCaptain",
                         "ClothingOuterCoatCaptainWhite",
                         "ClothingOuterCoatInteQMedical",
                         "ClothingOuterFlannelRed",
                         "ClothingOuterFlannelBlue",
                         "ClothingOuterFlannelGreen",
                     })
            {
                var item = entMan.SpawnAtPosition(proto, map.GridCoords);
                Assert.That(inventory.CanEquip(arachne, item, "outerClothing", out var reason), Is.True,
                    $"{proto} should be a jacket wearable by an arachne: {reason}");
                if (proto == "ClothingOuterWinterHoS")
                    continue; // Already inherited ArmorHoS's Tag before this change.

                Assert.That(tags.HasTag(item, "WhitelistChameleon"), Is.True,
                    $"{proto} must keep the inherited WhitelistChameleon tag.");
            }

            var wisdom = entMan.SpawnAtPosition("ClothingOuterCoatWisdom", map.GridCoords);
            Assert.That(inventory.CanEquip(arachne, wisdom, "outerClothing", out var wisdomReason), Is.True,
                $"ClothingOuterCoatWisdom should be wearable by an arachne: {wisdomReason}");
            Assert.That(tags.HasTag(wisdom, "WhitelistChameleon"), Is.False,
                "ClothingOuterCoatWisdom explicitly opted out of WhitelistChameleon before this change.");

            var armor = entMan.SpawnAtPosition("ClothingOuterVestArmorSec", map.GridCoords);
            Assert.That(inventory.CanEquip(arachne, armor, "outerClothing", out var armorReason), Is.True,
                $"Existing BroneArachne armor should remain wearable: {armorReason}");

            foreach (var proto in new[]
                     {
                         "ClothingOuterPoncho",
                         "ClothingOuterCoatLab",
                         "ClothingOuterCoatJensen",
                         "ClothingOuterHardsuitBasic",
                         "ClothingOuterHardsuitEVA",
                     })
            {
                var item = entMan.SpawnAtPosition(proto, map.GridCoords);
                Assert.That(inventory.CanEquip(arachne, item, "outerClothing", out _), Is.False,
                    $"{proto} must not be whitelisted for an arachne.");
            }
        });
    }
}
