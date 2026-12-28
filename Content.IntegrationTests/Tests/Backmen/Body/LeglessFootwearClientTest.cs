using Content.Client.Inventory;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Backmen.Surgery.Wounds.Systems;
using Content.Shared.Body.Part;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests.Backmen.Body;

[TestFixture]
public sealed class LeglessFootwearClientTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
        InLobby = false,
    };

    [Test]
    public async Task LosingOneLeg_ClearsShoesVisualOnClient()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;
        NetEntity netHuman = default;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var invSystem = entMan.System<InventorySystem>();
            human = entMan.Spawn("MobHuman", map.MapCoords);
            var shoes = entMan.Spawn("ClothingShoesColorBlack", map.MapCoords);
            Assert.That(invSystem.TryEquip(human, shoes, "shoes"), Is.True);
            netHuman = entMan.GetNetEntity(human);
        });

        await Pair.RunTicksSync(10);

        await Client.WaitAssertion(() =>
        {
            var clientHuman = Client.EntMan.GetEntity(netHuman);
            var slots = Client.EntMan.GetComponent<InventorySlotsComponent>(clientHuman);
            Assert.That(slots.VisualLayerKeys.TryGetValue("shoes", out var layers) && layers.Count > 0,
                Is.True, "Shoes should initially have a client visual layer.");
        });

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySystem = entMan.System<BkmBodySharedSystem>();
            var woundSystem = entMan.System<WoundSystem>();
            Assert.That(bodySystem.TryGetWoundableTargetByType(
                human, BodyPartType.Leg, BodyPartSymmetry.Left, out var leg), Is.True);
            woundSystem.DestroyWoundable(
                human, leg, entMan.GetComponent<WoundableComponent>(leg));
        });

        await Pair.RunTicksSync(10);

        await Client.WaitAssertion(() =>
        {
            var clientHuman = Client.EntMan.GetEntity(netHuman);
            var slots = Client.EntMan.GetComponent<InventorySlotsComponent>(clientHuman);
            Assert.That(slots.VisualLayerKeys.TryGetValue("shoes", out var layers) ? layers.Count : 0,
                Is.Zero, "Losing a leg must clear the shoes visual on the client.");
        });
    }
}
