using System;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Backmen.Surgery;
using Content.Server.Backmen.Surgery.Pain.Systems;
using Content.Server.Backmen.Surgery.Trauma.Systems;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery;
using Content.Shared.Backmen.Surgery.Body.Organs;
using Content.Shared.Backmen.Surgery.Consciousness.Components;
using Content.Shared.Backmen.Surgery.Consciousness.Systems;
using Content.Shared.Backmen.Surgery.Steps;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.FixedPoint;
using Content.Shared.Medical.Surgery.Conditions;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Surgery;

/// <summary>
/// Covers the ears and tongue organ surgeries and the organ integrity fallback used by HealOrgans.
/// </summary>
[TestFixture]
public sealed class EarsTongueSurgeryTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";
    private static readonly EntProtoId HealOrgans = "SurgeryHealOrgans";
    private static readonly EntProtoId HealOrgansStep = "SurgeryStepHealOrgans";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task EarsSurgery_PrototypesAreCorrect()
    {
        await Server.WaitAssertion(() =>
        {
            AssertOrganSurgery(Server.EntMan, "SurgeryRemoveEars", "SurgeryInsertEars", "SurgeryStepInsertEars",
                typeof(EarsComponent));
        });
    }

    [Test]
    public async Task TongueSurgery_PrototypesAreCorrect()
    {
        await Server.WaitAssertion(() =>
        {
            AssertOrganSurgery(Server.EntMan, "SurgeryRemoveTongue", "SurgeryInsertTongue", "SurgeryStepInsertTongue",
                typeof(TongueComponent));
        });
    }

    [Test]
    public async Task EarsSurgery_ValidityFollowsEarPresence()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var (head, ears) = GetHeadOrgan(entMan, bodySys, human, typeof(EarsComponent));

            AssertSurgeryValidity(entMan, human, head, "SurgeryRemoveEars", expected: true);
            AssertSurgeryValidity(entMan, human, head, "SurgeryInsertEars", expected: false);

            Assert.That(bodySys.RemoveOrgan(ears), Is.True, "Failed to remove the ears organ.");
            Assert.That(bodySys.TryGetInternalOrgansForHostPart(human, head, typeof(EarsComponent), out _), Is.False,
                "Removing the ears should leave no ear organ on the head.");

            AssertSurgeryValidity(entMan, human, head, "SurgeryRemoveEars", expected: false);
            AssertSurgeryValidity(entMan, human, head, "SurgeryInsertEars", expected: true);
        });
    }

    [Test]
    public async Task TongueSurgery_ValidityFollowsTonguePresence()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var (head, tongue) = GetHeadOrgan(entMan, bodySys, human, typeof(TongueComponent));

            AssertSurgeryValidity(entMan, human, head, "SurgeryRemoveTongue", expected: true);
            AssertSurgeryValidity(entMan, human, head, "SurgeryInsertTongue", expected: false);

            Assert.That(bodySys.RemoveOrgan(tongue), Is.True, "Failed to remove the tongue organ.");
            Assert.That(bodySys.TryGetInternalOrgansForHostPart(human, head, typeof(TongueComponent), out _), Is.False,
                "Removing the tongue should leave no tongue organ on the head.");

            AssertSurgeryValidity(entMan, human, head, "SurgeryRemoveTongue", expected: false);
            AssertSurgeryValidity(entMan, human, head, "SurgeryInsertTongue", expected: true);
        });
    }

    [Test]
    public async Task HealOrgans_ValidAndHealsDamagedEarWithoutTraumaEntity()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var trauma = entMan.System<ServerTraumaSystem>();
            var pain = entMan.System<ServerPainSystem>();
            var surgerySys = entMan.System<SurgerySystem>();

            var human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var (head, ears) = GetHeadOrgan(entMan, bodySys, human, typeof(EarsComponent));
            var earOrgan = entMan.GetComponent<OrganComponent>(ears);

            // A healthy head must not offer HealOrgans.
            AssertSurgeryValidity(entMan, human, head, HealOrgans, expected: false);

            Assert.That(
                trauma.TryAddOrganDamageModifier(ears, FixedPoint2.New(5), ears, "ears-tongue-surgery-test"),
                Is.True,
                "Failed to add ear organ damage.");
            Assert.That(earOrgan.OrganIntegrity, Is.LessThan(earOrgan.IntegrityCap),
                "Damaged ears should have integrity below their cap.");
            Assert.That(trauma.HasWoundableTrauma(head, TraumaType.OrganDamage), Is.False,
                "Test setup must not leave an OrganDamage trauma entity behind.");

            // Regression: HealOrgans must remain available when only organ integrity is damaged,
            // after the wound trauma entity has already been cleaned up.
            AssertSurgeryValidity(entMan, human, head, HealOrgans, expected: true);

            // Exercise the real treatment step completeness check. SurgeryStepPainInflicter
            // expects the surgical pain modifier that a completed operation step would have added.
            var surgery = surgerySys.GetSingleton(HealOrgans)!.Value;
            var step = surgerySys.GetSingleton(HealOrgansStep)!.Value;
            var nerveEnt = entMan.System<ConsciousnessSystem>().GetNerveSystem(human);
            Assert.That(nerveEnt, Is.Not.Null, "Human should have a nerve system.");
            var nerveSys = nerveEnt!.Value;
            Assert.That(
                pain.TryAddPainModifier(nerveSys, head, "SurgeryPain", FixedPoint2.New(1)),
                Is.True,
                "Failed to add the surgical pain modifier required by the step check.");

            Assert.That(surgerySys.IsStepComplete(human, head, HealOrgansStep, surgery), Is.False,
                "The heal-organs step must not complete while an organ under the part is damaged.");

            // Damage every other organ hosted by the head as well. The treatment handler should
            // repair all organ integrity modifiers under the operated part, not just the ears.
            var organs = bodySys.GetOrgansForWoundable(head).ToList();
            Assert.That(organs.Select(o => o.Component.Category?.Id), Does.Contain("Ears"));
            Assert.That(organs.Select(o => o.Component.Category?.Id), Does.Contain("Tongue"));
            foreach (var organ in organs)
            {
                if (organ.Id == ears)
                    continue;

                Assert.That(
                    trauma.TryAddOrganDamageModifier(organ.Id, FixedPoint2.New(2), organ.Id, "ears-tongue-surgery-test"),
                    Is.True,
                    $"Failed to add organ damage to {organ.Component.Category}.");
            }

            var stepEv = new SurgeryStepEvent(human, human, head, new List<EntityUid>(), surgery);
            entMan.EventBus.RaiseLocalEvent(step, ref stepEv);

            foreach (var organ in organs)
            {
                Assert.That(organ.Component.OrganIntegrity, Is.EqualTo(organ.Component.IntegrityCap),
                    $"HealOrgans should restore the {organ.Component.Category} organ to full integrity.");
                Assert.That(organ.Component.IntegrityModifiers, Is.Empty,
                    $"HealOrgans should remove all integrity modifiers from the {organ.Component.Category} organ.");
            }

            Assert.That(surgerySys.IsStepComplete(human, head, HealOrgansStep, surgery), Is.True,
                "The heal-organs step should complete once every organ under the part is healed.");
            AssertSurgeryValidity(entMan, human, head, HealOrgans, expected: false);
        });
    }

    private static (EntityUid Head, EntityUid Organ) GetHeadOrgan(
        IEntityManager entMan,
        BkmBodySharedSystem bodySys,
        EntityUid human,
        Type organComponentType)
    {
        Assert.That(bodySys.TryGetWoundableTargetByType(human, BodyPartType.Head, null, out var head), Is.True,
            "Human should have a head woundable target.");
        Assert.That(bodySys.TryGetInternalOrgansForHostPart(human, head, organComponentType, out var organs), Is.True,
            $"Human head should host an internal organ with {organComponentType.Name}.");
        Assert.That(organs, Is.Not.Null);
        Assert.That(organs!, Has.Count.EqualTo(1),
            $"Human head should host exactly one {organComponentType.Name} organ.");
        return (head, organs![0].Id);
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
            "SurgeryStepSawBones",
            "SurgeryStepClampInternalBleeders",
            "SurgeryStepRemoveOrgan",
        }), $"{removalId} should saw bones, clamp bleeders and remove the organ.");
        AssertPartCondition(entMan, removal, BodyPartType.Head);
        AssertOrganCondition(entMan, removal, organComponentType, inverse: false, reattaching: false);

        var insertion = entMan.Spawn(insertionId);
        var insertionComp = entMan.GetComponent<SurgeryComponent>(insertion);
        Assert.That(insertionComp.Requirement?.Id, Is.EqualTo("SurgeryOpenIncision"),
            $"{insertionId} should require SurgeryOpenIncision.");
        Assert.That(insertionComp.Steps.Select(s => s.Id), Is.EqualTo(new[]
        {
            "SurgeryStepSawBones",
            insertStepId,
            "SurgeryStepSealOrganWound",
        }), $"{insertionId} should saw bones, insert the organ and seal the wound.");
        AssertPartCondition(entMan, insertion, BodyPartType.Head);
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
        EntityUid head,
        string surgeryId,
        bool expected)
    {
        var surgery = entMan.Spawn(surgeryId);
        var ev = new SurgeryValidEvent(human, head);
        entMan.EventBus.RaiseLocalEvent(surgery, ref ev);
        Assert.That(ev.Cancelled, Is.EqualTo(!expected),
            $"{surgeryId} on {entMan.ToPrettyString(head)} should be {(expected ? "valid" : "cancelled")}.");
        entMan.DeleteEntity(surgery);
    }
}
