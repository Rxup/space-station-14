using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Body;
using Content.Server.Backmen.Medical;
using Content.Server.Hands.Systems;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Medical;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Body.Part;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Interaction;
using Content.Shared.Medical.Healing;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

[TestFixture]
public sealed class BandageVisualTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";
    private static readonly ProtoId<MarkingPrototype> ChestBandage = "GauzeStomach";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task Gauze_AddsChestMarking_AndExpiresAfterFiveMinutes()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;
        EntityUid chest = default;
        NetEntity netPatient = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            patient = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            netPatient = entMan.GetNetEntity(patient);

            var healer = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var gauze = entMan.SpawnEntity("Gauze", map.GridCoords);
            entMan.GetComponent<HealingComponent>(gauze).Delay = TimeSpan.Zero;

            var slash = new DamageSpecifier { DamageDict = { ["Slash"] = FixedPoint2.New(4) } };
            entMan.System<DamageableSystem>().ChangeDamage(patient, slash, targetPart: TargetBodyPart.Chest);

            var bodySys = entMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.TryGetWoundableTargetByType(
                patient, BodyPartType.Chest, null, out chest), Is.True);

            var hands = entMan.System<HandsSystem>();
            Assert.That(hands.TryPickupAnyHand(
                healer, gauze, checkActionBlocker: false, animateUser: false, animate: false), Is.True);

            var interact = new AfterInteractEvent(
                healer,
                gauze,
                patient,
                entMan.GetComponent<TransformComponent>(patient).Coordinates,
                true);
            entMan.EventBus.RaiseLocalEvent(gauze, interact);
            Assert.That(interact.Handled, Is.True);
        });

        await Pair.RunTicksSync(20);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.OrganHasMarking(chest, HumanoidVisualLayers.Chest, ChestBandage), Is.True,
                "Applying gauze must leave the matching bandage marking on the treated part.");

            Assert.That(entMan.TryGetComponent<ActiveBandageComponent>(chest, out var active), Is.True);
            var remaining = active!.ExpiresAt - Server.ResolveDependency<IGameTiming>().CurTime;
            Assert.That(remaining, Is.InRange(TimeSpan.FromMinutes(4.9), TimeSpan.FromMinutes(5)),
                "The bandage must stay on the patient for five minutes.");
        });

        await Client.WaitAssertion(() =>
        {
            var proto = Client.ResolveDependency<IPrototypeManager>().Index<MarkingPrototype>(ChestBandage);
            var sprite = (SpriteSpecifier.Rsi) proto.Sprites[0];
            var layerId = $"{proto.ID}-{sprite.RsiState}";
            var patientEntity = Client.EntMan.GetEntity(netPatient);
            var spriteComponent = Client.EntMan.GetComponent<SpriteComponent>(patientEntity);

            var spriteSystem = Client.EntMan.System<SpriteSystem>();
            Assert.That(spriteSystem.LayerMapTryGet((patientEntity, spriteComponent), layerId, out _, false), Is.True,
                "The bandage marking must be rendered as a sprite layer on the client.");
        });

        // Skip the remaining five minutes of simulated time and verify cleanup.
        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var active = entMan.GetComponent<ActiveBandageComponent>(chest);
            active.ExpiresAt = Server.ResolveDependency<IGameTiming>().CurTime;
        });

        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.OrganHasMarking(chest, HumanoidVisualLayers.Chest, ChestBandage), Is.False,
                "The bandage marking must disappear after its timer expires.");
            Assert.That(entMan.HasComponent<ActiveBandageComponent>(chest), Is.False);
        });

        await Client.WaitAssertion(() =>
        {
            var proto = Client.ResolveDependency<IPrototypeManager>().Index<MarkingPrototype>(ChestBandage);
            var sprite = (SpriteSpecifier.Rsi) proto.Sprites[0];
            var layerId = $"{proto.ID}-{sprite.RsiState}";
            var patientEntity = Client.EntMan.GetEntity(netPatient);
            var spriteComponent = Client.EntMan.GetComponent<SpriteComponent>(patientEntity);

            var spriteSystem = Client.EntMan.System<SpriteSystem>();
            Assert.That(spriteSystem.LayerMapTryGet((patientEntity, spriteComponent), layerId, out _, false), Is.False,
                "The bandage sprite layer must also be removed on the client.");
        });
    }

    [Test]
    public async Task Gauze_RestoresMissingMarkingOnRetreatment()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;
        EntityUid chest = default;
        EntityUid gauze = default;
        EntityUid healer = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            patient = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            healer = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            gauze = entMan.SpawnEntity("Gauze", map.GridCoords);
            entMan.GetComponent<HealingComponent>(gauze).Delay = TimeSpan.Zero;

            var slash = new DamageSpecifier { DamageDict = { ["Slash"] = FixedPoint2.New(4) } };
            entMan.System<DamageableSystem>().ChangeDamage(patient, slash, targetPart: TargetBodyPart.Chest);

            var bodySys = entMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.TryGetWoundableTargetByType(
                patient, BodyPartType.Chest, null, out chest), Is.True);

            Assert.That(entMan.System<HandsSystem>().TryPickupAnyHand(
                healer, gauze, checkActionBlocker: false, animateUser: false, animate: false), Is.True);

            var interact = new AfterInteractEvent(
                healer,
                gauze,
                patient,
                entMan.GetComponent<TransformComponent>(patient).Coordinates,
                true);
            entMan.EventBus.RaiseLocalEvent(gauze, interact);
            Assert.That(interact.Handled, Is.True);
        });

        await Pair.RunTicksSync(20);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.OrganHasMarking(chest, HumanoidVisualLayers.Chest, ChestBandage), Is.True);
            Assert.That(entMan.HasComponent<TemporaryBodyMarkingComponent>(chest), Is.True);

            // Simulate an appearance change (for example changeling transform)
            // that removes the dressing before the bandage timer expires.
            Assert.That(bodySys.RemoveMarking(chest, HumanoidVisualLayers.Chest, ChestBandage), Is.True);
            Assert.That(bodySys.OrganHasMarking(chest, HumanoidVisualLayers.Chest, ChestBandage), Is.False);

            entMan.EventBus.RaiseLocalEvent(
                gauze,
                new HealingAppliedEvent(healer, patient, chest));

            Assert.That(bodySys.OrganHasMarking(chest, HumanoidVisualLayers.Chest, ChestBandage), Is.True,
                "Re-applying a bandage must restore a missing dressing marking.");
            Assert.That(entMan.GetComponent<ActiveBandageComponent>(chest).OwnsMarking, Is.True);
        });

        await Server.WaitPost(() =>
        {
            var active = Server.EntMan.GetComponent<ActiveBandageComponent>(chest);
            active.ExpiresAt = Server.ResolveDependency<IGameTiming>().CurTime;
        });

        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.OrganHasMarking(chest, HumanoidVisualLayers.Chest, ChestBandage), Is.False);
            Assert.That(entMan.HasComponent<ActiveBandageComponent>(chest), Is.False);
            Assert.That(entMan.HasComponent<TemporaryBodyMarkingComponent>(chest), Is.False);
        });
    }

    [Test]
    public async Task Gauze_TemporaryMarkingIsNotCopiedToClone()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;
        EntityUid chest = default;
        EntityUid clone = default;
        EntityUid cloneChest = default;
        EntityUid healer = default;
        EntityUid gauze = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            patient = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            clone = entMan.SpawnAtPosition(MobHuman, map.GridCoords);

            healer = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            gauze = entMan.SpawnEntity("Gauze", map.GridCoords);
            entMan.GetComponent<HealingComponent>(gauze).Delay = TimeSpan.Zero;

            var bodySys = entMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.TryGetWoundableTargetByType(
                patient, BodyPartType.Chest, null, out chest), Is.True);
            Assert.That(bodySys.TryGetWoundableTargetByType(
                clone, BodyPartType.Chest, null, out cloneChest), Is.True);

            var slash = new DamageSpecifier { DamageDict = { ["Slash"] = FixedPoint2.New(4) } };
            entMan.System<DamageableSystem>().ChangeDamage(patient, slash, targetPart: TargetBodyPart.Chest);
            Assert.That(entMan.System<HandsSystem>().TryPickupAnyHand(
                healer, gauze, checkActionBlocker: false, animateUser: false, animate: false), Is.True);

            var interact = new AfterInteractEvent(
                healer,
                gauze,
                patient,
                entMan.GetComponent<TransformComponent>(patient).Coordinates,
                true);
            entMan.EventBus.RaiseLocalEvent(gauze, interact);
            Assert.That(interact.Handled, Is.True);
        });

        await Pair.RunTicksSync(20);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var visualBody = entMan.System<VisualBodySystem>();

            Assert.That(bodySys.OrganHasMarking(chest, HumanoidVisualLayers.Chest, ChestBandage), Is.True);

            visualBody.CopyAppearanceFrom(patient, clone);
            Assert.That(bodySys.OrganHasMarking(cloneChest, HumanoidVisualLayers.Chest, ChestBandage), Is.False,
                "A temporary bandage marking must not be copied to a clone.");
            Assert.That(entMan.HasComponent<ActiveBandageComponent>(cloneChest), Is.False);

            entMan.EventBus.RaiseLocalEvent(
                gauze,
                new HealingAppliedEvent(healer, clone, cloneChest));
            Assert.That(bodySys.OrganHasMarking(cloneChest, HumanoidVisualLayers.Chest, ChestBandage), Is.True);

            visualBody.CopyAppearanceFrom(patient, clone);
            Assert.That(bodySys.OrganHasMarking(cloneChest, HumanoidVisualLayers.Chest, ChestBandage), Is.True,
                "Copying appearance must preserve the recipient's active bandage.");
            Assert.That(entMan.HasComponent<TemporaryBodyMarkingComponent>(cloneChest), Is.True);

            Assert.That(visualBody.TryGatherMarkingsData(
                patient,
                null,
                out _,
                out _,
                out var applied,
                excludeTemporaryMarkings: true), Is.True);
            Assert.That(
                applied!.Values
                    .SelectMany(set => set.Values)
                    .SelectMany(markings => markings)
                    .Any(marking => marking.MarkingId == ChestBandage),
                Is.False,
                "Appearance snapshots must not contain temporary bandage markings.");
        });
    }

    [Test]
    public async Task Gauze_SurvivesInPlaceAppearanceRefresh()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;
        EntityUid chest = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            patient = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var healer = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var gauze = entMan.SpawnEntity("Gauze", map.GridCoords);
            entMan.GetComponent<HealingComponent>(gauze).Delay = TimeSpan.Zero;

            var bodySys = entMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.TryGetWoundableTargetByType(
                patient, BodyPartType.Chest, null, out chest), Is.True);

            var slash = new DamageSpecifier { DamageDict = { ["Slash"] = FixedPoint2.New(4) } };
            entMan.System<DamageableSystem>().ChangeDamage(patient, slash, targetPart: TargetBodyPart.Chest);
            Assert.That(entMan.System<HandsSystem>().TryPickupAnyHand(
                healer, gauze, checkActionBlocker: false, animateUser: false, animate: false), Is.True);

            var interact = new AfterInteractEvent(
                healer,
                gauze,
                patient,
                entMan.GetComponent<TransformComponent>(patient).Coordinates,
                true);
            entMan.EventBus.RaiseLocalEvent(gauze, interact);
            Assert.That(interact.Handled, Is.True);
        });

        await Pair.RunTicksSync(20);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var visualBody = entMan.System<VisualBodySystem>();

            Assert.That(visualBody.TryGatherMarkingsData(
                patient, null, out var profiles, out _, out var applied), Is.True);
            Assert.That(
                applied!.Values
                    .SelectMany(set => set.Values)
                    .SelectMany(markings => markings)
                    .Any(marking => marking.MarkingId == ChestBandage),
                Is.True,
                "Refreshing an existing body must keep its active dressing.");

            visualBody.ApplyProfiles(patient, profiles!);
            visualBody.ApplyMarkings(patient, applied);
            Assert.That(bodySys.OrganHasMarking(chest, HumanoidVisualLayers.Chest, ChestBandage), Is.True);
            Assert.That(entMan.HasComponent<ActiveBandageComponent>(chest), Is.True);

            Assert.That(visualBody.TryGatherMarkingsData(
                patient,
                null,
                out _,
                out _,
                out var permanentSnapshot,
                excludeTemporaryMarkings: true), Is.True);
            Assert.That(
                permanentSnapshot!.Values
                    .SelectMany(set => set.Values)
                    .SelectMany(markings => markings)
                    .Any(marking => marking.MarkingId == ChestBandage),
                Is.False,
                "A permanent appearance snapshot must omit temporary dressings.");

            visualBody.ApplyMarkings(patient, permanentSnapshot);
            Assert.That(bodySys.OrganHasMarking(chest, HumanoidVisualLayers.Chest, ChestBandage), Is.True,
                "Applying an appearance snapshot to the same body must keep its active dressing.");
            Assert.That(entMan.HasComponent<TemporaryBodyMarkingComponent>(chest), Is.True);
        });
    }
}
