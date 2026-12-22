using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Backmen.Body;
using Content.Shared.Backmen.Body.OrganRelations;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Backmen.Surgery.Wounds.Systems;
using Content.Shared.Body.Part;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics.Components;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests.Backmen.Surgery;

/// <summary>
/// Detachable limbs end up inside a <see cref="BkmDetachedBodyComponent"/> bundle at the patient's
/// position. The amputation launch has to be applied to that visible bundle, not to the organ
/// that DetachableOrganSystem has already moved into its container.
/// </summary>
[TestFixture]
public sealed class LimbLaunchTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private sealed class Setup
    {
        public EntityUid Patient;
        public EntityUid Chest;
        public EntityUid Arm;
        public Vector2 PatientPosition;
    }

    private async Task<Setup> CreateSetup(TestMapData map)
    {
        var setup = new Setup();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();

            setup.Patient = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Chest, null, out setup.Chest), Is.True,
                "Patient should have a chest.");
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Arm, BodyPartSymmetry.Left, out setup.Arm), Is.True,
                "Patient should have a left arm.");

            setup.PatientPosition = entMan.System<SharedTransformSystem>()
                .GetMapCoordinates(setup.Patient)
                .Position;
        });

        await Pair.RunTicksSync(5);
        return setup;
    }

    [Test]
    public async Task AmputateWoundable_LaunchesDetachedBundle()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);

        NetEntity netBundle = default;
        var startPosition = Vector2.Zero;
        var launchSpeed = 0f;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;

            entMan.System<WoundSystem>().AmputateWoundable(setup.Chest, setup.Arm);

            var containers = entMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainingContainer(setup.Arm, out var container), Is.True,
                "Amputated arm should have been moved into a detached-body bundle.");
            var bundle = container!.Owner;

            Assert.That(entMan.HasComponent<BkmDetachedBodyComponent>(bundle), Is.True,
                "Amputated arm should live inside a BkmDetachedBody bundle.");
            Assert.That(entMan.GetComponent<BkmDetachedBodyComponent>(bundle).RootOrgan, Is.EqualTo(setup.Arm),
                "The detached bundle should be rooted at the amputated arm.");

            Assert.That(entMan.TryGetComponent<PhysicsComponent>(bundle, out var bundlePhysics), Is.True,
                "Detached bundle should have physics so it can be launched.");
            launchSpeed = bundlePhysics!.LinearVelocity.Length();
            Assert.That(launchSpeed, Is.GreaterThan(0f),
                "The detached bundle must receive the amputation launch impulse.");

            // Only the outer bundle should be launched. The arm organ nested inside the bundle's
            // container must not receive an impulse of its own.
            if (entMan.TryGetComponent<PhysicsComponent>(setup.Arm, out var armPhysics))
            {
                Assert.That(armPhysics.LinearVelocity.LengthSquared(), Is.LessThan(0.01f),
                    "The contained arm organ must not be thrown separately from its bundle.");
            }

            startPosition = entMan.System<SharedTransformSystem>().GetMapCoordinates(bundle).Position;
            netBundle = entMan.GetNetEntity(bundle);
        });

        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bundle = entMan.GetEntity(netBundle);
            Assert.That(entMan.EntityExists(bundle), Is.True, "Detached bundle should still exist after the launch.");

            var endPosition = entMan.System<SharedTransformSystem>().GetMapCoordinates(bundle).Position;
            Assert.That((endPosition - startPosition).Length(), Is.GreaterThan(0.25f),
                $"Detached bundle should move away from the stump (initial launch speed {launchSpeed:F1}).");
            Assert.That((endPosition - setup.PatientPosition).Length(), Is.GreaterThan(0.25f),
                "Detached bundle must not stay at the patient's feet after amputation.");
        });
    }

    [Test]
    public async Task DestroyWoundable_LaunchesDetachedBundle()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);

        NetEntity netBundle = default;
        var startPosition = Vector2.Zero;
        var launchSpeed = 0f;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var armWoundable = entMan.GetComponent<WoundableComponent>(setup.Arm);

            entMan.System<WoundSystem>().DestroyWoundable(setup.Patient, setup.Arm, armWoundable);

            var containers = entMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainingContainer(setup.Arm, out var container), Is.True,
                "Destroyed arm should have been moved into a detached-body bundle.");
            var bundle = container!.Owner;

            Assert.That(entMan.HasComponent<BkmDetachedBodyComponent>(bundle), Is.True,
                "Destroyed arm should live inside a BkmDetachedBody bundle.");
            Assert.That(entMan.GetComponent<BkmDetachedBodyComponent>(bundle).RootOrgan, Is.EqualTo(setup.Arm),
                "The detached bundle should be rooted at the destroyed arm.");
            Assert.That(entMan.HasComponent<DestroyedOrganComponent>(setup.Arm), Is.True,
                "A limb destroyed by traumatic wound loss must be marked as destroyed.");

            Assert.That(entMan.TryGetComponent<PhysicsComponent>(bundle, out var bundlePhysics), Is.True,
                "Detached bundle should have physics so it can be launched.");
            launchSpeed = bundlePhysics!.LinearVelocity.Length();
            Assert.That(launchSpeed, Is.GreaterThan(0f),
                "The detached bundle must receive a launch impulse when its limb is destroyed.");

            if (entMan.TryGetComponent<PhysicsComponent>(setup.Arm, out var armPhysics))
            {
                Assert.That(armPhysics.LinearVelocity.LengthSquared(), Is.LessThan(0.01f),
                    "The contained arm organ must not be thrown separately from its bundle.");
            }

            startPosition = entMan.System<SharedTransformSystem>().GetMapCoordinates(bundle).Position;
            netBundle = entMan.GetNetEntity(bundle);
        });

        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bundle = entMan.GetEntity(netBundle);
            Assert.That(entMan.EntityExists(bundle), Is.True, "Detached bundle should still exist after the launch.");

            var endPosition = entMan.System<SharedTransformSystem>().GetMapCoordinates(bundle).Position;
            Assert.That((endPosition - startPosition).Length(), Is.GreaterThan(0.25f),
                $"Detached bundle should move away from the stump (initial launch speed {launchSpeed:F1}).");
            Assert.That((endPosition - setup.PatientPosition).Length(), Is.GreaterThan(0.25f),
                "Detached bundle must not stay at the patient's feet after dismemberment.");
        });
    }
}
