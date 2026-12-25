using Content.IntegrationTests.Fixtures;
using Content.Server.Backmen.Surgery.Trauma.Systems;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Backmen.Surgery.Traumas.Components;
using Content.Shared.Backmen.Surgery.Wounds;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Backmen.Surgery.Wounds.Systems;
using Content.Shared.Body.Part;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Zombies;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Zombies;

[TestFixture]
public sealed class ZombieDismembermentTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task ZombieLimb_DoesNotGoLossFromDamage()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var body = entMan.System<BkmBodySharedSystem>();
            var damageable = entMan.System<DamageableSystem>();
            var wounds = entMan.System<WoundSystem>();

            var zombie = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            entMan.EnsureComponent<ZombieComponent>(zombie);
            Assert.That(body.TryGetWoundableTargetByType(zombie, BodyPartType.Arm, BodyPartSymmetry.Left, out var arm),
                Is.True);

            damageable.ChangeDamage(arm, Damage("Piercing", FixedPoint2.New(50)), ignoreResistances: true);
            AssertAttached(entMan, body, zombie, arm);

            // Even enough raw severity to exceed the limb's cap must stop at Critical for a zombie.
            Assert.That(wounds.TryInduceWound(arm, "Piercing", FixedPoint2.New(400), out _), Is.True);
            Assert.That(entMan.GetComponent<WoundableComponent>(arm).WoundableSeverity,
                Is.EqualTo(WoundableSeverity.Critical));
            AssertAttached(entMan, body, zombie, arm);
        });
    }

    [Test]
    public async Task ZombieLimb_DoesNotGoLossFromDismembermentTrauma()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var body = entMan.System<BkmBodySharedSystem>();
            var wounds = entMan.System<WoundSystem>();
            var trauma = entMan.System<ServerTraumaSystem>();

            var zombie = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            entMan.EnsureComponent<ZombieComponent>(zombie);
            Assert.That(body.TryGetWoundableTargetByType(zombie, BodyPartType.Arm, BodyPartSymmetry.Left, out var arm),
                Is.True);

            Assert.That(wounds.TryInduceWound(arm, "Blunt", FixedPoint2.New(10), out var wound), Is.True);
            var inflicter = entMan.GetComponent<TraumaInflicterComponent>(wound!.Value.Owner);

            Assert.That(trauma.TryApplyTraumas(
                (arm, entMan.GetComponent<WoundableComponent>(arm)),
                (wound.Value.Owner, inflicter),
                new[] { TraumaType.Dismemberment },
                FixedPoint2.New(10)), Is.True);

            AssertAttached(entMan, body, zombie, arm);
        });
    }

    private static DamageSpecifier Damage(string type, FixedPoint2 amount)
    {
        return new DamageSpecifier { DamageDict = { [type] = amount } };
    }

    private static void AssertAttached(
        IEntityManager entMan,
        BkmBodySharedSystem body,
        EntityUid zombie,
        EntityUid arm)
    {
        Assert.That(entMan.EntityExists(arm), Is.True, "A zombie's limb must not be detached/deleted.");
        Assert.That(body.TryGetWoundableTargetByType(zombie, BodyPartType.Arm, BodyPartSymmetry.Left, out var current),
            Is.True);
        Assert.That(current, Is.EqualTo(arm));
        Assert.That(entMan.GetComponent<WoundableComponent>(arm).WoundableSeverity,
            Is.Not.EqualTo(WoundableSeverity.Loss));
    }
}
