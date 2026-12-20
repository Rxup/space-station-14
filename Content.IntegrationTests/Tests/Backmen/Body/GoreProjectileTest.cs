using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Backmen.Body.Systems;
using Content.Shared.Backmen.Body.OrganRelations;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Body;
using Content.Shared.Damage.Components;
using Content.Shared.Item;
using Content.Shared.Physics;
using Content.Shared.Projectiles;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests.Backmen.Body;

/// <summary>
/// Detaching an external limb leaves short-lived, purely visual gore projectile entities.
/// </summary>
[TestFixture]
public sealed class GoreProjectileTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task SurgicalLimbDetach_SpawnsClientVisibleGoreThatDespawns()
    {
        var map = await Pair.CreateTestMap();
        var maxLifetime = 0f;
        EntityUid trackedGore = default;
        var initialSpeed = 0f;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var patient = entMan.SpawnEntity("MobHuman", map.MapCoords);
            var organBody = entMan.System<BodySystem>();
            var bodySys = entMan.System<BkmBodySharedSystem>();

            Assert.That(organBody.TryGetOrganByCategory(patient, "LegLeft", out var leg), Is.True);
            Assert.That(bodySys.RemoveOrgan(leg, entMan.GetComponent<OrganComponent>(leg)), Is.True);

            var gore = FindGore(entMan);
            Assert.That(gore, Has.Count.EqualTo(BkmDetachmentGoreSystem.SurgeryGoreCount),
                "Surgical limb detach should spawn the configured number of gore projectiles.");

            foreach (var uid in gore)
            {
                AssertVisualOnlyGore(entMan, uid);
                maxLifetime = Math.Max(maxLifetime, entMan.GetComponent<TimedDespawnComponent>(uid).Lifetime);
                if (trackedGore == default)
                {
                    trackedGore = uid;
                    initialSpeed = entMan.GetComponent<PhysicsComponent>(uid).LinearVelocity.Length();
                }
            }
        });

        await Pair.RunTicksSync(6);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.EntityExists(trackedGore), Is.True,
                "Tracked gore should still be alive briefly after spawn.");
            var speed = Server.EntMan.GetComponent<PhysicsComponent>(trackedGore).LinearVelocity.Length();
            Assert.That(speed, Is.LessThan(initialSpeed), "Gore projectile speed should decay over time.");
        });

        await Client.WaitAssertion(() =>
        {
            var clientGore = FindGore(Client.EntMan);
            Assert.That(clientGore, Has.Count.EqualTo(BkmDetachmentGoreSystem.SurgeryGoreCount),
                "Connected clients should receive the spawned gore projectiles.");

            foreach (var uid in clientGore)
            {
                Assert.That(Client.EntMan.TryGetComponent<SpriteComponent>(uid, out var sprite), Is.True,
                    "Gore projectiles should render with a sprite on the client.");
                Assert.That(sprite!.AllLayers.Any(), Is.True, "Gore sprites should have at least one layer.");
            }
        });

        await RunSeconds(maxLifetime + 0.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(FindGore(Server.EntMan), Is.Empty,
                "Gore projectiles should despawn after their configured lifetime.");
        });

        await Pair.RunUntilSynced();

        await Client.WaitAssertion(() =>
        {
            Assert.That(FindGore(Client.EntMan), Is.Empty,
                "Despawned gore projectiles should also be removed on the client.");
        });
    }

    [Test]
    public async Task ViolentLimbDetach_SpawnsMoreGoreProjectiles()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var patient = entMan.SpawnEntity("MobHuman", map.MapCoords);
            var organBody = entMan.System<BodySystem>();
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var detachable = entMan.System<DetachableOrganSystem>();

            Assert.That(organBody.TryGetOrganByCategory(patient, "ArmLeft", out var arm), Is.True);

            using (detachable.EnterViolentDetach())
            {
                Assert.That(bodySys.RemoveOrgan(arm, entMan.GetComponent<OrganComponent>(arm)), Is.True);
            }

            var gore = FindGore(entMan);
            Assert.That(gore, Has.Count.EqualTo(BkmDetachmentGoreSystem.ViolentGoreCount),
                "Violent limb detach should spawn its configured number of gore projectiles.");

            foreach (var uid in gore)
            {
                AssertVisualOnlyGore(entMan, uid);
            }
        });
    }

    [Test]
    public async Task ChestAndInternalOrganDetach_DoesNotSpawnGore()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var organBody = entMan.System<BodySystem>();
            var bodySys = entMan.System<BkmBodySharedSystem>();

            var chestPatient = entMan.SpawnEntity("MobHuman", map.MapCoords);
            var chest = FindChestLikeOrgan(entMan, chestPatient);
            Assert.That(organBody.TryGetOrganByCategory(chestPatient, "Brain", out var brain), Is.True);
            Assert.That(organBody.TryGetOrganByCategory(chestPatient, "Eyes", out var eyes), Is.True);
            Assert.That(bodySys.RemoveOrgan(chest, entMan.GetComponent<OrganComponent>(chest)), Is.True);
            Assert.That(entMan.EntityQuery<BkmDetachedBodyComponent>().Any(), Is.True,
                "Chest removal should still create its detached bundle.");
            Assert.That(FindGore(entMan), Is.Empty, "Chest detach must not spawn limb gore.");
            Assert.That(entMan.GetComponent<OrganComponent>(brain).Body, Is.EqualTo(chestPatient),
                "Removing Chest must keep Brain with the retained Head.");
            Assert.That(entMan.GetComponent<OrganComponent>(eyes).Body, Is.EqualTo(chestPatient),
                "Removing Chest must keep Eyes with the retained Head.");

            var organPatient = entMan.SpawnEntity("MobHuman", map.MapCoords);
            Assert.That(organBody.TryGetOrganByCategory(organPatient, "Heart", out var heart), Is.True);
            Assert.That(bodySys.RemoveOrgan(heart, entMan.GetComponent<OrganComponent>(heart)), Is.True);
            Assert.That(entMan.EntityQuery<BkmDetachedBodyComponent>().Count(), Is.EqualTo(1),
                "Internal organ removal should not create a detached limb bundle.");
            Assert.That(FindGore(entMan), Is.Empty, "Internal organ removal must not spawn limb gore.");
        });
    }

    [Test]
    public async Task ExtractingOrganFromDetachedBundle_DoesNotSpawnGore()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var patient = entMan.SpawnEntity("MobHuman", map.MapCoords);
            var organBody = entMan.System<BodySystem>();
            var bodySys = entMan.System<BkmBodySharedSystem>();

            Assert.That(organBody.TryGetOrganByCategory(patient, "LegLeft", out var leg), Is.True);
            Assert.That(bodySys.RemoveOrgan(leg, entMan.GetComponent<OrganComponent>(leg)), Is.True);

            // Clear the gore left by the original patient detach.
            foreach (var gore in FindGore(entMan))
            {
                entMan.DeleteEntity(gore);
            }

            EntityUid bundle = default;
            var query = entMan.EntityQueryEnumerator<BkmDetachedBodyComponent, BodyComponent>();
            while (query.MoveNext(out var uid, out _, out var body))
            {
                if (body.Organs?.Contains(leg) == true)
                {
                    bundle = uid;
                    break;
                }
            }

            Assert.That(bundle, Is.Not.EqualTo(EntityUid.Invalid));
            Assert.That(bodySys.RemoveOrgan(leg, entMan.GetComponent<OrganComponent>(leg)), Is.True);
            Assert.That(FindGore(entMan), Is.Empty,
                "Extracting an organ from an already detached bundle must not spawn gore.");
        });
    }

    private static void AssertVisualOnlyGore(IEntityManager entMan, EntityUid uid)
    {
        Assert.That(entMan.TryGetComponent<ProjectileComponent>(uid, out var projectile), Is.True,
            "Gore should be a real projectile entity.");
        Assert.That(projectile!.Damage.Empty, Is.True, "Gore projectiles must not deal damage.");
        Assert.That(projectile.OnlyCollideWhenShot, Is.False, "Gore should collide with walls rather than fly through them.");
        Assert.That(projectile.DeleteOnCollide, Is.True, "Gore should disappear on wall impact.");
        Assert.That(entMan.HasComponent<DamageableComponent>(uid), Is.False,
            "Gore projectiles must not be damageable.");
        Assert.That(entMan.HasComponent<ItemComponent>(uid), Is.False,
            "Gore projectiles must not be pickup-able items.");
        Assert.That(entMan.HasComponent<EmbeddableProjectileComponent>(uid), Is.False,
            "Gore projectiles must not embed themselves into targets.");

        Assert.That(entMan.TryGetComponent<PhysicsComponent>(uid, out var physics), Is.True);
        Assert.That(physics!.BodyType, Is.EqualTo(BodyType.Dynamic));
        Assert.That(physics.BodyStatus, Is.EqualTo(BodyStatus.InAir));
        Assert.That(physics.LinearVelocity.LengthSquared(), Is.GreaterThan(0f),
            "Gore projectiles should fly outwards.");
        Assert.That(physics.LinearDamping, Is.GreaterThan(1f),
            "Gore projectiles should lose speed over time.");

        Assert.That(entMan.TryGetComponent<TimedDespawnComponent>(uid, out var despawn), Is.True);
        Assert.That(despawn!.Lifetime, Is.InRange(0.5f, 1.5f),
            "Gore projectiles should expire after a short visual-only lifetime.");

        Assert.That(entMan.TryGetComponent<FixturesComponent>(uid, out var fixtures), Is.True);
        Assert.That(fixtures!.Fixtures.Count, Is.GreaterThan(0));
        Assert.That(fixtures.Fixtures.ContainsKey("projectile"), Is.True,
            "Gore must use the projectile fixture so the projectile collision handler sees it.");
        foreach (var (id, fixture) in fixtures.Fixtures)
        {
            Assert.That(fixture.Hard, Is.False, "Gore projectiles must not have hard collision fixtures.");
            Assert.That(fixture.CollisionLayer, Is.Zero, "Gore projectiles must not be on any collision layer.");
            if (id == "projectile")
            {
                Assert.That((fixture.CollisionMask & (int) CollisionGroup.Impassable) != 0, Is.True,
                    "Gore must collide with walls.");
                Assert.That((fixture.CollisionMask & (int) CollisionGroup.BulletImpassable) == 0, Is.True,
                    "Gore must not immediately collide with the patient or other mobs.");
            }
            else
            {
                Assert.That(fixture.CollisionMask, Is.Zero, "Gore projectiles must not collide with anything else.");
            }
        }
    }

    private static List<EntityUid> FindGore(IEntityManager entMan)
    {
        var result = new List<EntityUid>();
        var query = entMan.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var meta))
        {
            if (meta.EntityPrototype?.ID is { } id
                && id.StartsWith(BkmDetachmentGoreSystem.GorePrototypePrefix, StringComparison.Ordinal))
            {
                result.Add(uid);
            }
        }

        return result;
    }

    private static EntityUid FindChestLikeOrgan(IEntityManager entMan, EntityUid patient)
    {
        foreach (var organ in entMan.GetComponent<BodyComponent>(patient).Organs?.ContainedEntities ?? [])
        {
            if (entMan.TryGetComponent<OrganComponent>(organ, out var organComp)
                && organComp.Category is { } category
                && (category == "Chest" || category == "Groin"))
            {
                return organ;
            }
        }

        Assert.Fail("Patient should have a chest-like organ.");
        return EntityUid.Invalid;
    }
}
