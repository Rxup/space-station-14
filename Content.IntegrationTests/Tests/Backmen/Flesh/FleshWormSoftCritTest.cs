using Content.IntegrationTests.Fixtures;
using Content.Server.Backmen.Flesh;
using Content.Server.Body.Components;
using Content.Server.NPC.HTN;
using Content.Shared.Damage.Systems;
using Content.Shared.Backmen.Flesh;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Temperature.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Flesh;

[TestFixture]
public sealed class FleshWormSoftCritTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";
    private static readonly EntProtoId MobFleshWorm = "MobFleshWorm";
    private static readonly EntProtoId MobHeadcrabNPC = "MobHeadcrabNPC";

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
            target = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            entMan.RemoveComponent<RespiratorComponent>(target);
            entMan.RemoveComponent<TemperatureDamageComponent>(target);
            entMan.System<MobStateSystem>().ChangeMobState(target, MobState.SoftCritical);

            worm = entMan.SpawnAtPosition(MobFleshWorm, map.GridCoords);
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

    [Test]
    public async Task HeadcrabPounceDoesNotImmediatelyReapplyPeriodicDamage()
    {
        var map = await Pair.CreateTestMap();
        EntityUid target = default;
        EntityUid worm = default;
        FixedPoint2 afterPounce = FixedPoint2.Zero;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            target = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            entMan.RemoveComponent<RespiratorComponent>(target);
            entMan.RemoveComponent<TemperatureDamageComponent>(target);

            worm = entMan.SpawnAtPosition(MobHeadcrabNPC, map.GridCoords);
            entMan.RemoveComponent<HTNComponent>(worm);

            // Keep the test deterministic: no random head trauma, and an almost-expired chew timer.
            var wormComp = entMan.GetComponent<FleshWormComponent>(worm);
            var wormType = typeof(FleshWormComponent);
            wormType.GetField("HeadTraumaChance")!.SetValue(wormComp, 0f);
            wormType.GetField("Accumulator")!.SetValue(wormComp, 4.8f);

            var damage = entMan.System<DamageableSystem>();
            var before = damage.GetTotalDamage(target);
            Assert.That(entMan.System<FleshWormSystem>().TryPounce(worm, target, rollChance: false), Is.True);
            afterPounce = damage.GetTotalDamage(target);
            Assert.That(afterPounce, Is.GreaterThan(before),
                "The pounce itself should deal its configured damage.");
        });

        // Crossing the old residual timer boundary must not trigger an extra bite.
        await Pair.RunSeconds(1f);

        await Server.WaitAssertion(() =>
        {
            var damage = Server.EntMan.System<DamageableSystem>();
            var afterTick = damage.GetTotalDamage(target);
            Assert.That(afterTick, Is.EqualTo(afterPounce),
                $"A freshly attached headcrab must not immediately deal a second periodic bite. Before: {afterPounce}, after: {afterTick}");
        });
    }
}
