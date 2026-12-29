using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Salvage;

[TestFixture]
public sealed class OreBagMagnetTest : GameTest
{
    private static readonly EntProtoId OreBag = "OreBag";
    private static readonly EntProtoId SteelOre = "SteelOre";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task OreBagMagnetRespectsItemToggle()
    {
        var testMap = await Pair.CreateTestMap();
        EntityUid bag = default;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            bag = entMan.SpawnAtPosition(OreBag, testMap.GridCoords);
            Assert.That(entMan.TryGetComponent<MagnetPickupComponent>(bag, out var magnet), Is.True);
            Assert.That(entMan.TryGetComponent<ItemToggleComponent>(bag, out var toggle), Is.True);
            Assert.That(toggle!.Activated, Is.False, "Ore bag should start with its magnet disabled.");

            // The bag is normally on a belt; bypass the slot check so the test can focus on the toggle.
            magnet!.SlotFlags = null;
            entMan.SpawnAtPosition(SteelOre, testMap.GridCoords);
        });

        await Server.WaitRunTicks(90);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var storage = entMan.GetComponent<StorageComponent>(bag);
            Assert.That(storage.Container.ContainedEntities, Is.Empty,
                "A disabled ore bag must not pull ore.");

            var toggleSystem = entMan.System<ItemToggleSystem>();
            Assert.That(toggleSystem.Toggle(bag), Is.True);
        });

        await Server.WaitRunTicks(90);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var storage = entMan.GetComponent<StorageComponent>(bag);
            Assert.That(entMan.GetComponent<ItemToggleComponent>(bag).Activated, Is.True);
            Assert.That(storage.Container.ContainedEntities.Count, Is.GreaterThan(0),
                "An enabled ore bag should pull nearby ore.");
        });
    }
}
