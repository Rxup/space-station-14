using Content.IntegrationTests.Fixtures;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Backmen.Combat;

[TestFixture]
public sealed class DragonFireballTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task DragonBreathActionShoots()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var dragon = Server.EntMan.SpawnAtPosition("MobDragon", map.GridCoords);
            var actionGun = Server.EntMan.GetComponent<ActionGunComponent>(dragon);
            var gun = actionGun.Gun!.Value;
            var ammo = Server.EntMan.GetComponent<BasicEntityAmmoProviderComponent>(gun);

            Assert.That(actionGun.ActionEntity, Is.Not.Null);
            Assert.That(ammo.Count, Is.EqualTo(1));

            var ev = new ActionGunShootEvent
            {
                Performer = dragon,
                Target = map.GridCoords,
            };
            Server.EntMan.EventBus.RaiseLocalEvent(dragon, ev);

            Assert.That(ammo.Count, Is.EqualTo(0), "Dragon breath action should consume ammo.");
        });
    }
}
