using Content.IntegrationTests.Fixtures;
using Content.Server.Backmen.Flesh;
using Content.Server.Body.Components;
using Content.Server.NPC.HTN;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Temperature.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Backmen.Flesh;

[TestFixture]
public sealed class FleshWormSoftCritTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
    };

    [Test]
    public async Task WormStaysAttachedAndDamagesSoftCritTarget()
    {
        var map = await Pair.CreateTestMap();
        EntityUid target = default;
        EntityUid worm = default;
        FixedPoint2 damageBefore = FixedPoint2.Zero;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            target = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            entMan.RemoveComponent<RespiratorComponent>(target);
            entMan.RemoveComponent<TemperatureDamageComponent>(target);
            entMan.System<MobStateSystem>().ChangeMobState(target, MobState.SoftCritical);

            worm = entMan.SpawnAtPosition("MobFleshWorm", map.GridCoords);
            entMan.RemoveComponent<HTNComponent>(worm);

            Assert.That(entMan.System<FleshWormSystem>().TryPounce(worm, target, rollChance: false), Is.True,
                "The worm should be able to pounce on a soft-critical target.");
            Assert.That(entMan.System<InventorySystem>().TryGetSlotEntity(target, "mask", out var mask)
                        && mask == worm,
                Is.True,
                "The worm should be equipped in the target's mask slot after the pounce.");
            damageBefore = entMan.System<DamageableSystem>().GetTotalDamage(target);
        });

        await Pair.RunSeconds(5.5f);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var damageAfter = entMan.System<DamageableSystem>().GetTotalDamage(target);
            Assert.That(damageAfter, Is.GreaterThan(damageBefore),
                "A worm attached to a soft-critical target must keep dealing periodic damage.");
            Assert.That(entMan.System<InventorySystem>().TryGetSlotEntity(target, "mask", out var mask)
                        && mask == worm,
                Is.True,
                "A worm must stay attached to a soft-critical target after the periodic update.");
        });
    }
}
