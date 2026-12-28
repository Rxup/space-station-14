using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Backmen.Projectiles.ImpactMarks;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Projectiles;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests.Backmen.Projectiles;

[TestFixture]
public sealed class ImpactMarksTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task StructuresRecordImpactMarks()
    {
        var testMap = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var physics = entMan.System<SharedPhysicsSystem>();

            var wall = entMan.SpawnAtPosition("WallSolid", testMap.GridCoords);
            var window = entMan.SpawnAtPosition("Window", testMap.GridCoords.Offset(new Vector2(2f, 0f)));

            Assert.That(entMan.HasComponent<BulletHolesComponent>(wall), Is.True);
            Assert.That(entMan.HasComponent<ImpactDebrisComponent>(wall), Is.True);
            Assert.That(entMan.HasComponent<ImpactDebrisComponent>(window), Is.True);

            var bullet = entMan.SpawnAtPosition("BulletKinetic", testMap.GridCoords);
            physics.SetLinearVelocity(
                bullet,
                new Vector2(10f, 0f),
                body: entMan.GetComponent<PhysicsComponent>(bullet));

            var damage = new DamageSpecifier(
                Server.ProtoMan.Index<DamageTypePrototype>("Blunt"),
                FixedPoint2.New(10));
            var hit = new ProjectileHitEvent(damage, wall);
            entMan.EventBus.RaiseLocalEvent(bullet, ref hit);

            Assert.That(entMan.GetComponent<BulletHolesComponent>(wall).Holes.Count, Is.EqualTo(1));
        });
    }
}
