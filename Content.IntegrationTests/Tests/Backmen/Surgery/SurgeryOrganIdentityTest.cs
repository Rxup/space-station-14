using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Backmen.Body.OrganRelations;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery;
using Content.Shared.Backmen.Surgery.Body.Organs;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.Medical.Surgery.Conditions;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Backmen.Surgery;

/// <summary>
/// Regression coverage for nubody surgery identity: <see cref="OrganComponent"/> is authoritative
/// over the legacy <see cref="BodyPartComponent"/>, and internal organ host lookup follows the
/// runtime <see cref="OrganRelationSystem"/> graph instead of a hardcoded category table.
/// </summary>
[TestFixture]
public sealed class SurgeryOrganIdentityTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public async Task PartCondition_PrefersOrganCategoryOverStaleBodyPart()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var patient = entMan.SpawnEntity("MobHuman", map.MapCoords);

            Assert.That(
                bodySys.TryGetWoundableTargetByType(patient, BodyPartType.Arm, BodyPartSymmetry.Left, out var arm),
                Is.True,
                "Human should have a left arm woundable target.");

            // A reattached limb can still carry legacy BodyPartComponent metadata that no longer
            // matches its authoritative organ category.
            var stalePart = entMan.EnsureComponent<BodyPartComponent>(arm);
            stalePart.PartType = BodyPartType.Head;
            stalePart.Symmetry = BodyPartSymmetry.Right;
            stalePart.Body = patient;

            AssertPartCondition(entMan, patient, arm, BodyPartType.Arm, BodyPartSymmetry.Left, expected: true);
            AssertPartCondition(entMan, patient, arm, BodyPartType.Head, BodyPartSymmetry.Right, expected: false);
            AssertPartCondition(entMan, patient, arm, BodyPartType.Arm, BodyPartSymmetry.Right, expected: false);
            AssertPartCondition(entMan, patient, arm, BodyPartType.Arm, symmetry: null, expected: true);
        });
    }

    [Test]
    public async Task PartCondition_LegacyFallbackRequiresOwnedBodyPartAndNoOrgan()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var patient = entMan.SpawnEntity("MobHuman", map.MapCoords);
            var legacyArm = entMan.SpawnEntity("LeftArmHuman", MapCoordinates.Nullspace);

            Assert.That(entMan.HasComponent<OrganComponent>(legacyArm), Is.False,
                "LeftArmHuman should be a legacy body part item without OrganComponent.");
            Assert.That(entMan.TryGetComponent<BodyPartComponent>(legacyArm, out var part), Is.True);

            // A legacy part that is not attached to the operated body must not validate.
            AssertPartCondition(entMan, patient, legacyArm, BodyPartType.Arm, BodyPartSymmetry.Left, expected: false);

            part!.Body = patient;
            AssertPartCondition(entMan, patient, legacyArm, BodyPartType.Arm, BodyPartSymmetry.Left, expected: true);
            AssertPartCondition(entMan, patient, legacyArm, BodyPartType.Leg, BodyPartSymmetry.Left, expected: false);

            // Once the item has an OrganComponent, its organ identity wins even if the legacy
            // metadata still matches the operated body.
            var otherPatient = entMan.SpawnEntity("MobHuman", map.MapCoords);
            entMan.EnsureComponent<OrganComponent>(legacyArm);
            entMan.System<BodySystem>().SetOrganCategory(legacyArm, "ArmLeft");
            Assert.That(bodySys.InsertOrganIntoBody(otherPatient, legacyArm), Is.True);

            AssertPartCondition(entMan, patient, legacyArm, BodyPartType.Arm, BodyPartSymmetry.Left, expected: false,
                "Legacy metadata must not validate a part whose organ belongs to another body.");
            AssertPartCondition(entMan, otherPatient, legacyArm, BodyPartType.Arm, BodyPartSymmetry.Left, expected: true);
        });
    }

    [Test]
    public async Task InternalOrgans_AreScopedToTheirHostChildren()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var patient = entMan.SpawnEntity("MobHuman", map.MapCoords);

            Assert.That(bodySys.TryGetWoundableTargetByType(patient, BodyPartType.Chest, null, out var chest), Is.True);
            Assert.That(bodySys.TryGetWoundableTargetByType(patient, BodyPartType.Head, null, out var head), Is.True);

            var chestOrgans = bodySys.GetOrgansForWoundable(chest).ToList();
            var headOrgans = bodySys.GetOrgansForWoundable(head).ToList();
            var chestCategories = chestOrgans.Select(x => x.Component.Category!.Value.Id).ToList();
            var headCategories = headOrgans.Select(x => x.Component.Category!.Value.Id).ToList();

            Assert.That(chestCategories,
                Is.EquivalentTo(new[] { "Heart", "Lungs", "Stomach", "Liver", "Kidneys", "Appendix" }),
                "Chest surgery must see exactly its internal children.");
            Assert.That(headCategories,
                Is.EquivalentTo(new[] { "Brain", "Eyes", "Tongue", "Ears" }),
                "Head surgery must see exactly its internal children.");

            Assert.That(chestCategories, Does.Not.Contain("Brain"),
                "The brain is an internal organ of Head, not of Chest.");
            Assert.That(headCategories, Does.Not.Contain("Heart"),
                "The heart is an internal organ of Chest, not of Head.");

            var externalIds = SurgeryBodyPartMapping.ExternalCategories.Select(x => x.Id).ToList();
            Assert.That(externalIds.Intersect(chestCategories), Is.Empty,
                "External organs must not leak into chest internals.");
            Assert.That(externalIds.Intersect(headCategories), Is.Empty,
                "External organs must not leak into head internals.");
            Assert.That(chestOrgans.Any(x => entMan.HasComponent<WoundableComponent>(x.Id)), Is.False,
                "Woundable external children must not be returned as internal organs.");
            Assert.That(headOrgans.Any(x => entMan.HasComponent<WoundableComponent>(x.Id)), Is.False,
                "Woundable external children must not be returned as internal organs.");

            Assert.That(bodySys.TryGetInternalOrgansForHostPart(patient, chest, typeof(OrganComponent), out var allChest),
                Is.True);
            Assert.That(allChest!.Select(x => x.Organ.Category!.Value.Id), Is.EquivalentTo(chestCategories));
            Assert.That(bodySys.TryGetInternalOrgansForHostPart(patient, head, typeof(OrganComponent), out var allHead),
                Is.True);
            Assert.That(allHead!.Select(x => x.Organ.Category!.Value.Id), Is.EquivalentTo(headCategories));

            Assert.That(bodySys.TryGetInternalOrgansForHostPart(patient, chest, typeof(BrainComponent), out _), Is.False);
            Assert.That(bodySys.TryGetInternalOrgansForHostPart(patient, head, typeof(HeartComponent), out _), Is.False);
        });
    }

    [Test]
    public async Task InternalOrgans_FollowRewiredOrganRelationGraph()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var organBody = entMan.System<BodySystem>();
            var relations = entMan.System<OrganRelationSystem>();
            var patient = entMan.SpawnEntity("MobHuman", map.MapCoords);

            Assert.That(bodySys.TryGetWoundableTargetByType(patient, BodyPartType.Chest, null, out var chest), Is.True);
            Assert.That(bodySys.TryGetWoundableTargetByType(patient, BodyPartType.Head, null, out var head), Is.True);
            Assert.That(organBody.TryGetOrganByCategory(patient, "Heart", out var heart), Is.True);

            Assert.That(bodySys.TryGetInternalOrgansForHostPart(patient, chest, typeof(HeartComponent), out var chestHearts),
                Is.True);
            Assert.That(chestHearts!.Any(x => x.Id == heart.Owner), Is.True);

            // Re-home the heart under the head in the relation graph while it stays in the body.
            relations.Orphan(heart.Owner);
            relations.Relate(head, heart.Owner);

            Assert.That(bodySys.TryGetInternalOrgansForHostPart(patient, chest, typeof(HeartComponent), out _), Is.False,
                "Chest must stop resolving the heart once the relation graph no longer hosts it under Chest.");
            Assert.That(bodySys.TryGetInternalOrgansForHostPart(patient, head, typeof(HeartComponent), out var headHearts),
                Is.True,
                "Head must resolve the heart after the relation graph reparents it under Head.");
            Assert.That(headHearts!.Any(x => x.Id == heart.Owner), Is.True);

            Assert.That(bodySys.GetOrgansForWoundable(chest).Any(x => x.Id == heart.Owner), Is.False);
            Assert.That(bodySys.GetOrgansForWoundable(head).Any(x => x.Id == heart.Owner), Is.True);
            Assert.That(bodySys.GetOrgansForWoundable(chest).Select(x => x.Component.Category!.Value.Id),
                Is.EquivalentTo(new[] { "Lungs", "Stomach", "Liver", "Kidneys", "Appendix" }));
        });
    }

    private static void AssertPartCondition(
        IEntityManager entMan,
        EntityUid body,
        EntityUid part,
        BodyPartType type,
        BodyPartSymmetry? symmetry,
        bool expected,
        string context = null)
    {
        var condition = entMan.SpawnEntity(null, MapCoordinates.Nullspace);
        var comp = entMan.AddComponent<SurgeryPartConditionComponent>(condition);
        comp.Part = type;
        comp.Symmetry = symmetry;

        var ev = new SurgeryValidEvent(body, part);
        entMan.EventBus.RaiseLocalEvent(condition, ref ev);

        var message = $"SurgeryPartCondition({type}, {symmetry}) on {entMan.ToPrettyString(part)}: " +
                      $"expected valid={expected}, cancelled={ev.Cancelled}";
        if (context != null)
            message += $" ({context})";

        Assert.That(!ev.Cancelled, Is.EqualTo(expected), message);
        entMan.DeleteEntity(condition);
    }
}
