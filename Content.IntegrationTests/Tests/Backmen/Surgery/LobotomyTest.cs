using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Backmen.Surgery;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery;
using Content.Shared.Backmen.Surgery.Steps;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.FixedPoint;
using Content.Shared.Medical.Surgery.Conditions;
using Content.Shared.StatusEffectNew;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Surgery;

[TestFixture]
public sealed class LobotomyTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";
    private static readonly EntProtoId Lobotomize = "SurgeryLobotomize";
    private static readonly EntProtoId LobotomyStep = "SurgeryStepLobotomize";
    private static readonly EntProtoId MendBrain = "SurgeryMendBrainTissue";
    private static readonly EntProtoId MendBrainStep = "SurgeryStepMendBrainTissue";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task Lobotomy_OnlyDamagesBrain_AndMendHealsIt()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var body = entMan.System<BkmBodySharedSystem>();
            var organBody = entMan.System<BodySystem>();
            var surgerySys = entMan.System<SurgerySystem>();

            Assert.That(body.TryGetWoundableTargetByType(human, BodyPartType.Head, null, out var head), Is.True);
            Assert.That(organBody.TryGetOrganByCategory(human, "Brain", out var brain), Is.True);
            var lobotomySurgery = surgerySys.GetSingleton(Lobotomize)!.Value;
            var mendBrainSurgery = surgerySys.GetSingleton(MendBrain)!.Value;

            AssertSurgeryValidity(entMan, human, head, Lobotomize, true);
            AssertSurgeryValidity(entMan, human, head, MendBrain, false);
            Assert.That(surgerySys.IsStepComplete(human, head, LobotomyStep, lobotomySurgery), Is.False,
                "The lobotomy step must not be complete before it has run.");

            var lobotomy = surgerySys.GetSingleton(LobotomyStep)!.Value;
            var stepComp = entMan.GetComponent<SurgeryStepComponent>(lobotomy);
            Assert.That(stepComp.BodyStatusEffectAdd is { Count: > 0 } effects
                && effects.Contains("StatusEffectSpeechOhio"), Is.False,
                "Lobotomy must no longer add a speech accent.");

            var stepEv = new SurgeryStepDamageChangeEvent(human, human, head, lobotomy);
            entMan.EventBus.RaiseLocalEvent(lobotomy, ref stepEv);

            Assert.That(brain.Comp.OrganIntegrity, Is.EqualTo(brain.Comp.IntegrityCap - FixedPoint2.New(10)),
                "Lobotomy should directly damage the brain by 10 integrity.");
            Assert.That(surgerySys.IsStepComplete(human, head, LobotomyStep, lobotomySurgery), Is.True,
                "Lobotomy should complete based on the persistent brain-damage state.");
            Assert.That(entMan.System<StatusEffectsSystem>().HasStatusEffect(human, "StatusEffectSpeechOhio"), Is.False,
                "Lobotomy must not apply the Ohio speech accent.");
            AssertSurgeryValidity(entMan, human, head, Lobotomize, false);
            AssertSurgeryValidity(entMan, human, head, MendBrain, true);
            Assert.That(surgerySys.IsStepComplete(human, head, MendBrainStep, mendBrainSurgery), Is.False,
                "Mend brain tissue must not be complete while the brain is still damaged.");

            var mend = surgerySys.GetSingleton(MendBrainStep)!.Value;
            var mendEv = new SurgeryStepDamageChangeEvent(human, human, head, mend);
            entMan.EventBus.RaiseLocalEvent(mend, ref mendEv);

            Assert.That(brain.Comp.OrganIntegrity, Is.EqualTo(brain.Comp.IntegrityCap),
                "Mend brain tissue should heal the lobotomy damage.");
            Assert.That(surgerySys.IsStepComplete(human, head, MendBrainStep, mendBrainSurgery), Is.True,
                "Mend brain tissue should complete once the brain integrity is restored.");
            Assert.That(surgerySys.IsStepComplete(human, head, LobotomyStep, lobotomySurgery), Is.False,
                "After the brain heals, a new lobotomy must be required again.");
            Assert.That(entMan.System<StatusEffectsSystem>().HasStatusEffect(human, "StatusEffectSpeechOhio"), Is.False);
            AssertSurgeryValidity(entMan, human, head, Lobotomize, true);
            AssertSurgeryValidity(entMan, human, head, MendBrain, false);
        });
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
            $"{surgeryId} on the head should be {(expected ? "valid" : "cancelled")}.");
        entMan.DeleteEntity(surgery);
    }
}
