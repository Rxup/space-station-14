using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Pair;
using Content.Server.Hands.Systems;
using Content.Server.Medical.BiomassReclaimer;
using Content.Server.Power.Components;
using Content.Shared.Backmen.Body.OrganRelations;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.CCVar;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

[TestFixture]
[EnsureCVar(Side.Server, typeof(CCVars), nameof(CCVars.BiomassEasyMode), true)]
public sealed class BiomassReclaimerBodyPartsTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    private static EntityUid CreateReclaimer(IEntityManager entMan, TestMapData map)
    {
        var reclaimer = entMan.SpawnAtPosition("BiomassReclaimer", map.GridCoords);
        var reclaimerXform = entMan.GetComponent<TransformComponent>(reclaimer);
        if (!reclaimerXform.Anchored)
            entMan.System<SharedTransformSystem>().AnchorEntity(reclaimer, reclaimerXform);

        if (entMan.TryGetComponent<ApcPowerReceiverComponent>(reclaimer, out var power))
            power.Powered = true;

        var reclaimerComp = entMan.GetComponent<BiomassReclaimerComponent>(reclaimer);
        reclaimerComp.BaseInsertionDelay = 0f;
        reclaimerComp.ProcessingTimePerUnitMass = 5f;
        return reclaimer;
    }

    private static EntityUid CreateUserWithItem(IEntityManager entMan, TestMapData map, EntityUid item)
    {
        var user = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
        var hands = entMan.System<HandsSystem>();
        Assert.That(hands.TryPickupAnyHand(user, item,
            checkActionBlocker: false, animateUser: false, animate: false), Is.True);
        return user;
    }

    [Test]
    public async Task BiomassReclaimerAcceptsRawOrgans()
    {
        var map = await Pair.CreateTestMap();
        EntityUid reclaimer = default;
        EntityUid brain = default;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            reclaimer = CreateReclaimer(entMan, map);
            brain = entMan.SpawnAtPosition("OrganHumanBrain", map.GridCoords);
            var user = CreateUserWithItem(entMan, map, brain);
            var ev = new AfterInteractUsingEvent(user, brain, reclaimer, map.GridCoords, true);
            entMan.EventBus.RaiseLocalEvent(reclaimer, ev);
        });

        await Pair.RunTicksSync(20);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.Deleted(brain), Is.True);
            var reclaimerComp = Server.EntMan.GetComponent<BiomassReclaimerComponent>(reclaimer);
            Assert.That(reclaimerComp.ProcessingTimer, Is.GreaterThan(0f));
        });
    }

    [Test]
    public async Task BiomassReclaimerAcceptsDetachedLimbBundle()
    {
        var map = await Pair.CreateTestMap();
        EntityUid reclaimer = default;
        EntityUid bundle = default;
        EntityUid arm = default;
        EntityUid hand = default;
        var expectedMass = 0f;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            reclaimer = CreateReclaimer(entMan, map);
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var patient = entMan.SpawnAtPosition("MobHuman", map.GridCoords);

            Assert.That(bodySys.TryGetWoundableTargetByType(
                patient, BodyPartType.Arm, BodyPartSymmetry.Left, out arm), Is.True);
            Assert.That(bodySys.TryGetWoundableTargetByType(
                patient, BodyPartType.Hand, BodyPartSymmetry.Left, out hand), Is.True);
            Assert.That(bodySys.RemoveOrgan(arm), Is.True);

            var containers = entMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainingContainer(arm, out var armContainer), Is.True);
            bundle = armContainer!.Owner;
            Assert.That(entMan.HasComponent<BkmDetachedBodyComponent>(bundle), Is.True);
            Assert.That(containers.TryGetContainingContainer(hand, out var handContainer), Is.True);
            Assert.That(handContainer!.Owner, Is.EqualTo(bundle));

            expectedMass = entMan.GetComponent<PhysicsComponent>(bundle).FixturesMass
                + entMan.GetComponent<PhysicsComponent>(arm).FixturesMass
                + entMan.GetComponent<PhysicsComponent>(hand).FixturesMass;

            var user = CreateUserWithItem(entMan, map, bundle);
            var ev = new AfterInteractUsingEvent(user, bundle, reclaimer, map.GridCoords, true);
            entMan.EventBus.RaiseLocalEvent(reclaimer, ev);
        });

        await Pair.RunTicksSync(20);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var reclaimerComp = entMan.GetComponent<BiomassReclaimerComponent>(reclaimer);
            Assert.That(reclaimerComp.ProcessingTimer, Is.GreaterThan(0f));
            Assert.That(reclaimerComp.CurrentExpectedYield,
                Is.EqualTo(expectedMass * reclaimerComp.YieldPerUnitMass).Within(0.01f),
                "Detached bundle processing should include the mass of all contained organs.");
            Assert.That(entMan.Deleted(bundle), Is.True);
            Assert.That(entMan.Deleted(arm), Is.True);
            Assert.That(entMan.Deleted(hand), Is.True,
                "The detached bundle contents must be consumed with the bundle.");
        });
    }

    [Test]
    public async Task BiomassReclaimerRejectsSouledBrain()
    {
        var map = await Pair.CreateTestMap();
        EntityUid reclaimer = default;
        EntityUid brain = default;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            reclaimer = CreateReclaimer(entMan, map);
            brain = entMan.SpawnAtPosition("OrganHumanBrain", map.GridCoords);
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(ServerSession!.UserId);
            minds.TransferTo(mind, brain);

            var user = CreateUserWithItem(entMan, map, brain);
            var ev = new AfterInteractUsingEvent(user, brain, reclaimer, map.GridCoords, true);
            entMan.EventBus.RaiseLocalEvent(reclaimer, ev);
        });

        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.EntityExists(brain), Is.True);
            var reclaimerComp = Server.EntMan.GetComponent<BiomassReclaimerComponent>(reclaimer);
            Assert.That(reclaimerComp.ProcessingTimer, Is.EqualTo(0f));
        });
    }

    [Test]
    public async Task BiomassReclaimerRejectsBundleWithSouledBrain()
    {
        var map = await Pair.CreateTestMap();
        EntityUid reclaimer = default;
        EntityUid bundle = default;
        EntityUid brain = default;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            reclaimer = CreateReclaimer(entMan, map);
            var bodySys = entMan.System<BkmBodySharedSystem>();
            bundle = entMan.SpawnEntity("BackmenDetachedBody", map.MapCoords);
            var head = entMan.SpawnEntity("OrganHumanHead", MapCoordinates.Nullspace);
            brain = entMan.SpawnEntity("OrganHumanBrain", MapCoordinates.Nullspace);
            Assert.That(bodySys.InsertOrganIntoBody(bundle, head), Is.True);
            Assert.That(bodySys.InsertOrganIntoBody(bundle, brain), Is.True);

            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(ServerSession!.UserId);
            minds.TransferTo(mind, brain);

            var user = CreateUserWithItem(entMan, map, bundle);
            var ev = new AfterInteractUsingEvent(user, bundle, reclaimer, map.GridCoords, true);
            entMan.EventBus.RaiseLocalEvent(reclaimer, ev);
        });

        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.EntityExists(bundle), Is.True);
            Assert.That(Server.EntMan.EntityExists(brain), Is.True);
            var reclaimerComp = Server.EntMan.GetComponent<BiomassReclaimerComponent>(reclaimer);
            Assert.That(reclaimerComp.ProcessingTimer, Is.EqualTo(0f));
        });
    }

    [Test]
    public async Task BiomassReclaimerRechecksSoulBeforeStartingProcessing()
    {
        var map = await Pair.CreateTestMap();
        EntityUid reclaimer = default;
        EntityUid brain = default;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            reclaimer = CreateReclaimer(entMan, map);
            entMan.GetComponent<BiomassReclaimerComponent>(reclaimer).BaseInsertionDelay = 1f;
            brain = entMan.SpawnAtPosition("OrganHumanBrain", map.GridCoords);
            var user = CreateUserWithItem(entMan, map, brain);
            var ev = new AfterInteractUsingEvent(user, brain, reclaimer, map.GridCoords, true);
            entMan.EventBus.RaiseLocalEvent(reclaimer, ev);
        });

        await Pair.RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            var minds = Server.EntMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(ServerSession!.UserId);
            minds.TransferTo(mind, brain);
            Assert.That(minds.TryGetMind(brain, out _, out _), Is.True);
        });

        await Pair.RunTicksSync(160);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.EntityExists(brain), Is.True,
                "A brain that gains an active mind during the DoAfter must not be processed.");
            var reclaimerComp = Server.EntMan.GetComponent<BiomassReclaimerComponent>(reclaimer);
            Assert.That(reclaimerComp.ProcessingTimer, Is.EqualTo(0f));
        });
    }
}
