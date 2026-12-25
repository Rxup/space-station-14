using System;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery;
using Content.Shared.Backmen.Surgery.Body.Organs;
using Content.Shared.Backmen.Surgery.Steps;
using Content.Shared.Body.Part;
using Content.Shared.Medical.Surgery.Conditions;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Surgery;

/// <summary>
/// Covers the kidney organ surgery pair and its marker component.
/// </summary>
[TestFixture]
public sealed class KidneySurgeryTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task KidneysSurgery_PrototypesAreCorrect()
    {
        await Server.WaitAssertion(() =>
        {
            AssertOrganSurgery(Server.EntMan, "SurgeryRemoveKidneys", "SurgeryInsertKidneys",
                "SurgeryStepInsertKidneys", typeof(KidneysComponent));
        });
    }

    [Test]
    public async Task KidneysSurgery_ValidityFollowsKidneyPresence()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);

            Assert.That(bodySys.TryGetWoundableTargetByType(human, BodyPartType.Chest, null, out var chest),
                Is.True, "Human should have a chest woundable target.");
            Assert.That(bodySys.TryGetInternalOrgansForHostPart(human, chest, typeof(KidneysComponent), out var organs),
                Is.True, "Human chest should host kidneys.");
            Assert.That(organs, Is.Not.Null);
            Assert.That(organs!, Has.Count.EqualTo(1), "Human chest should host a single kidneys organ.");

            AssertSurgeryValidity(entMan, human, chest, "SurgeryRemoveKidneys", expected: true);
            AssertSurgeryValidity(entMan, human, chest, "SurgeryInsertKidneys", expected: false);

            Assert.That(bodySys.RemoveOrgan(organs![0].Id), Is.True, "Failed to remove the kidneys organ.");
            Assert.That(bodySys.TryGetInternalOrgansForHostPart(human, chest, typeof(KidneysComponent), out _),
                Is.False, "Removing the kidneys should leave no kidney organ on the chest.");

            AssertSurgeryValidity(entMan, human, chest, "SurgeryRemoveKidneys", expected: false);
            AssertSurgeryValidity(entMan, human, chest, "SurgeryInsertKidneys", expected: true);
        });
    }

    private static void AssertOrganSurgery(
        IEntityManager entMan,
        string removalId,
        string insertionId,
        string insertStepId,
        Type organComponentType)
    {
        var removal = entMan.Spawn(removalId);
        var removalComp = entMan.GetComponent<SurgeryComponent>(removal);
        Assert.That(removalComp.Requirement?.Id, Is.EqualTo("SurgeryOpenIncision"),
            $"{removalId} should require SurgeryOpenIncision.");
        Assert.That(removalComp.Steps.Select(s => s.Id), Is.EqualTo(new[]
        {
            "SurgeryStepCarefulIncisionScalpel",
            "SurgeryStepClampInternalBleeders",
            "SurgeryStepRemoveOrgan",
        }), $"{removalId} should make a careful incision, clamp bleeders and remove the organ.");
        AssertPartCondition(entMan, removal, BodyPartType.Chest);
        AssertOrganCondition(entMan, removal, organComponentType, inverse: false, reattaching: false);

        var insertion = entMan.Spawn(insertionId);
        var insertionComp = entMan.GetComponent<SurgeryComponent>(insertion);
        Assert.That(insertionComp.Requirement?.Id, Is.EqualTo("SurgeryOpenIncision"),
            $"{insertionId} should require SurgeryOpenIncision.");
        Assert.That(insertionComp.Steps.Select(s => s.Id), Is.EqualTo(new[]
        {
            insertStepId,
            "SurgeryStepSealOrganWound",
        }), $"{insertionId} should insert the organ and seal the wound.");
        AssertPartCondition(entMan, insertion, BodyPartType.Chest);
        AssertOrganCondition(entMan, insertion, organComponentType, inverse: true, reattaching: true);

        var insertionStep = entMan.Spawn(insertStepId);
        Assert.That(entMan.HasComponent<SurgeryAddOrganStepComponent>(insertionStep), Is.True,
            $"{insertStepId} should inherit the SurgeryStepInsertOrgan behaviour.");
        Assert.That(entMan.HasComponent<SurgeryRemoveOrganStepComponent>(insertionStep), Is.False,
            $"{insertStepId} must not remove organs.");

        entMan.DeleteEntity(removal);
        entMan.DeleteEntity(insertion);
        entMan.DeleteEntity(insertionStep);
    }

    private static void AssertPartCondition(IEntityManager entMan, EntityUid surgery, BodyPartType part)
    {
        Assert.That(entMan.TryGetComponent<SurgeryPartConditionComponent>(surgery, out var condition), Is.True,
            $"{entMan.ToPrettyString(surgery)} should have a SurgeryPartCondition.");
        Assert.That(condition!.Part, Is.EqualTo(part));
        Assert.That(condition.Symmetry, Is.Null);
        Assert.That(condition.Inverse, Is.False);
    }

    private static void AssertOrganCondition(
        IEntityManager entMan,
        EntityUid surgery,
        Type organComponentType,
        bool inverse,
        bool reattaching)
    {
        Assert.That(entMan.TryGetComponent<SurgeryOrganConditionComponent>(surgery, out var condition), Is.True,
            $"{entMan.ToPrettyString(surgery)} should have a SurgeryOrganCondition.");
        Assert.That(condition!.Organ, Is.Not.Null);
        Assert.That(condition.Organ!.Values.Any(reg => reg.Component.GetType() == organComponentType), Is.True,
            $"{entMan.ToPrettyString(surgery)} should require {organComponentType.Name}.");
        Assert.That(condition.Inverse, Is.EqualTo(inverse));
        Assert.That(condition.Reattaching, Is.EqualTo(reattaching));
    }

    private static void AssertSurgeryValidity(
        IEntityManager entMan,
        EntityUid human,
        EntityUid chest,
        string surgeryId,
        bool expected)
    {
        var surgery = entMan.Spawn(surgeryId);
        var ev = new SurgeryValidEvent(human, chest);
        entMan.EventBus.RaiseLocalEvent(surgery, ref ev);
        Assert.That(ev.Cancelled, Is.EqualTo(!expected),
            $"{surgeryId} on {entMan.ToPrettyString(chest)} should be {(expected ? "valid" : "cancelled")}.");
        entMan.DeleteEntity(surgery);
    }
}
