using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Atmos.Rotting;
using Content.Server.Backmen.Surgery;
using Content.Server.Backmen.Surgery.Pain.Systems;
using Content.Server.Backmen.Surgery.Trauma.Systems;
using Content.Server.Body.Components;
using Content.Server.Storage.EntitySystems;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Body;
using Content.Shared.Backmen.Surgery;
using Content.Shared.Backmen.CCVar;
using Content.Shared.Backmen.Surgery.Body.Subsystems;
using Content.Shared.Backmen.Surgery.Body.Organs;
using Content.Shared.Backmen.Surgery.Conditions;
using Content.Shared.Backmen.Surgery.Consciousness.Systems;
using Content.Shared.Backmen.Surgery.Steps.Parts;
using Content.Shared.Backmen.Surgery.Traumas.Components;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Backmen.Surgery.Wounds.Systems;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.Mobs.Systems;
using Content.Shared.Prying.Components;
using Content.Shared.Timing;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Medical.Surgery.Conditions;
using Content.Shared.Mobs;
using Content.Shared.Standing;
using Content.Shared.StatusEffectNew;
using Content.Shared.Storage;
using Content.Shared.Temperature.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests.Backmen.Surgery;

[TestFixture]
public sealed class SurgeryMechanicsTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private static readonly EntProtoId OpenIncision = "SurgeryOpenIncision";
    private static readonly EntProtoId OpenRibcage = "SurgeryOpenRibcage";
    private static readonly EntProtoId RemoveHeart = "SurgeryRemoveHeart";
    private static readonly EntProtoId InsertHeart = "SurgeryInsertHeart";
    private static readonly EntProtoId CloseIncision = "SurgeryCloseIncision";

    private sealed class Setup
    {
        public EntityUid Surgeon;
        public EntityUid Patient;
        public EntityUid Chest;
        public EntityUid Bag;
    }

    private async Task<Setup> CreateSetup(TestMapData map, params string[] extraTools)
    {
        var setup = new Setup();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            setup.Surgeon = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            setup.Patient = entMan.SpawnAtPosition("MobHuman", map.GridCoords);

            // The synthetic test map has no breathable atmosphere. Without this the mobs
            // asphyxiate during longer operation chains and drop their tools.
            entMan.RemoveComponent<RespiratorComponent>(setup.Surgeon);
            entMan.RemoveComponent<RespiratorComponent>(setup.Patient);
            // The same vacuum also causes cold burns, which keep the burn-tending step alive.
            entMan.RemoveComponent<TemperatureDamageComponent>(setup.Patient);
            entMan.EnsureComponent<SanitizedComponent>(setup.Surgeon);

            Assert.That(
                entMan.System<BkmBodySharedSystem>().TryGetWoundableTargetByType(
                    setup.Patient, BodyPartType.Chest, null, out setup.Chest),
                Is.True);

            Assert.That(entMan.System<StandingStateSystem>().Down(setup.Patient), Is.True);

            setup.Bag = entMan.SpawnAtPosition("ClothingBackpack", map.GridCoords);
            var storage = entMan.System<StorageSystem>();
            var tools = new[]
            {
                "Scalpel",
                "Retractor",
                "Saw",
                "Hemostat",
                "Cautery",
                "BoneGel",
            };

            foreach (var toolId in tools.Concat(extraTools))
            {
                var tool = entMan.SpawnAtPosition(toolId, map.GridCoords);
                Assert.That(storage.Insert(setup.Bag, tool, out _), Is.True, $"Could not store {toolId}");
            }

            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(
                setup.Surgeon, setup.Bag, checkActionBlocker: false), Is.True);
        });

        await Pair.RunTicksSync(15);
        return setup;
    }

    private async Task RunSurgery(Setup setup, EntProtoId surgeryId, EntityUid? target = null, int maxTicksPerStep = 900)
    {
        var surgerySys = Server.EntMan.System<SurgerySystem>();
        EntityUid surgeryEnt = default;
        EntProtoId[] steps = default!;
        var part = target ?? setup.Chest;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            surgeryEnt = surgerySys.GetSingleton(surgeryId)!.Value;
            steps = entMan.GetComponent<SurgeryComponent>(surgeryEnt).Steps.ToArray();
        });

        foreach (var stepId in steps)
        {
            var complete = false;
            await Server.WaitAssertion(() =>
            {
                complete = surgerySys.IsStepComplete(setup.Patient, part, stepId, surgeryEnt);
            });

            if (complete)
                continue;

            await Server.WaitPost(() =>
            {
                var msg = new SurgeryStepChosenBuiMsg(
                    Server.EntMan.GetNetEntity(part),
                    surgeryId,
                    stepId,
                    false)
                {
                    Entity = Server.EntMan.GetNetEntity(setup.Patient),
                    Actor = setup.Surgeon,
                    UiKey = SurgeryUIKey.Key,
                };
                Server.EntMan.EventBus.RaiseLocalEvent(setup.Patient, msg);
            });

            var elapsed = 0;
            var done = false;
            while (!done && elapsed < maxTicksPerStep)
            {
                await Pair.RunTicksSync(5);
                elapsed += 5;
                await Server.WaitAssertion(() =>
                {
                    done = surgerySys.IsStepComplete(setup.Patient, part, stepId, surgeryEnt);
                });
            }

            var diag = "";
            if (!done)
            {
                await Server.WaitAssertion(() =>
                {
                    var stepEnt = surgerySys.GetSingleton(stepId)!.Value;
                    var can = surgerySys.CanPerformStep(setup.Surgeon, setup.Patient, part, stepEnt, false,
                        out var popup, out var reason, out _);
                    var validEv = new SurgeryValidEvent(setup.Patient, part);
                    Server.EntMan.EventBus.RaiseLocalEvent(surgeryEnt, ref validEv);
                    var partAlive = Server.EntMan.EntityExists(part);
                    var organBody = partAlive && Server.EntMan.TryGetComponent<OrganComponent>(part, out var partOrgan)
                        ? partOrgan.Body?.Id.ToString() ?? "null"
                        : "none";
                    var patientDead = Server.EntMan.System<MobStateSystem>().IsDead(setup.Patient);
                    var patientDown = Server.EntMan.System<StandingStateSystem>().IsDown(setup.Patient);
                    diag = $"CanPerformStep={can} reason={reason} popup={popup} surgeryValid={!validEv.Cancelled} " +
                           $"partAlive={partAlive} partOrganBody={organBody} patientDead={patientDead} patientDown={patientDown}";
                });
            }

            Assert.That(done, Is.True, $"{surgeryId}/{stepId} did not complete after {elapsed} ticks. {diag}");
        }
    }

    [Test]
    public async Task OpenIncision_AppliesSurgeryDamageChangeEffect()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);

        await RunSurgery(setup, OpenIncision);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var damageableSys = entMan.System<DamageableSystem>();
            Assert.That(entMan.TryGetComponent<DamageableComponent>(setup.Patient, out var patientDamageable), Is.True);
            Assert.That(entMan.TryGetComponent<DamageableComponent>(setup.Chest, out var chestDamageable), Is.True);
            var damage = damageableSys.GetAllDamage((setup.Patient, patientDamageable));
            var chestDamage = damageableSys.GetAllDamage((setup.Chest, chestDamageable));
            var diag = $"patient=[{damage}] chest=[{chestDamage}]";
            Assert.That(
                damage.DamageDict.TryGetValue("Bloodloss", out var bloodloss) && bloodloss > FixedPoint2.Zero
                || chestDamage.DamageDict.TryGetValue("Bloodloss", out bloodloss) && bloodloss > FixedPoint2.Zero,
                Is.True,
                $"Opening an incision should deal Bloodloss damage from SurgeryDamageChangeEffect. {diag}");
            Assert.That(entMan.HasComponent<IncisionOpenComponent>(setup.Chest), Is.True);
            Assert.That(entMan.HasComponent<SkinRetractedComponent>(setup.Chest), Is.True);
        });
    }

    [Test]
    public async Task TendWoundsBrute_Completes()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map, "OmnimedTool");

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            entMan.System<DamageableSystem>().ChangeDamage(
                setup.Patient,
                new DamageSpecifier { DamageDict = { ["Blunt"] = FixedPoint2.New(4) } },
                targetPart: TargetBodyPart.Chest);
            Assert.That(entMan.System<WoundSystem>().HasDamageOfGroup(setup.Chest, "Brute", healable: true), Is.True);

        });

        await RunSurgery(setup, "SurgeryTendWoundsBrute");

        await Server.WaitAssertion(() =>
        {
            Assert.That(
                Server.EntMan.System<WoundSystem>().HasDamageOfGroup(setup.Chest, "Brute", healable: true),
                Is.False,
                "Tend Brute Wounds must be able to repair and seal the wound.");
        });
    }

    [Test]
    public async Task TendWoundsBurn_Completes()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map, "OmnimedTool");

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            entMan.System<DamageableSystem>().ChangeDamage(
                setup.Patient,
                new DamageSpecifier { DamageDict = { ["Heat"] = FixedPoint2.New(4) } },
                targetPart: TargetBodyPart.Chest);
            Assert.That(entMan.System<WoundSystem>().HasDamageOfGroup(setup.Chest, "Burn", healable: true), Is.True);
        });

        await Pair.RunTicksSync(10);
        await RunSurgery(setup, "SurgeryTendWoundsBurn");

        await Server.WaitAssertion(() =>
        {
            Assert.That(
                Server.EntMan.System<WoundSystem>().HasDamageOfGroup(setup.Chest, "Burn", healable: true),
                Is.False,
                "Tend Burn Wounds must be able to repair and seal the wound.");
        });
    }

    [Test]
    public async Task SawBones_UsesConfiguredStepDuration()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);
        var surgerySys = Server.EntMan.System<SurgerySystem>();

        await RunSurgery(setup, OpenIncision);

        var surgeryEnt = surgerySys.GetSingleton(OpenRibcage)!.Value;
        var sawStep = new EntProtoId("SurgeryStepSawBones");
        var start = SGameTiming.CurTick.Value;
        await RunSurgery(setup, OpenRibcage);
        var elapsed = SGameTiming.CurTick.Value - start;

        await Server.WaitAssertion(() =>
        {
            Assert.That(surgerySys.IsStepComplete(setup.Patient, setup.Chest, sawStep, surgeryEnt), Is.True);
        });

        // SurgeryStepSawBones has duration 4s; before the fix every step was hardcoded to 2s.
        Assert.That(elapsed, Is.GreaterThanOrEqualTo(100),
            $"Expected the 4 second SawBones step to take at least ~120 ticks, whole surgery took {elapsed} ticks.");
    }

    [Test]
    public async Task HeartSwapAndCloseIncision_CompletesAndClearsState()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map, "OrganHumanHeart");

        await RunSurgery(setup, OpenIncision);
        await RunSurgery(setup, OpenRibcage);
        await RunSurgery(setup, RemoveHeart);

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var hands = entMan.System<SharedHandsSystem>();

            // The removed heart is picked up into the surgeon's free hand. Remove it so the
            // donor heart from the bag is the organ that actually gets transplanted.
            foreach (var held in hands.EnumerateHeld(setup.Surgeon).ToArray())
            {
                if (held != setup.Bag)
                    entMan.DeleteEntity(held);
            }

            entMan.System<RottingSystem>().AddAccumulator(setup.Patient, TimeSpan.FromMinutes(3));
            Assert.That(entMan.GetComponent<PerishableComponent>(setup.Patient).RotAccumulator,
                Is.GreaterThan(TimeSpan.FromMinutes(2)));
        });

        await RunSurgery(setup, InsertHeart);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            Assert.That(
                entMan.System<BkmBodySharedSystem>().TryGetInternalOrgansForHostPart(
                    setup.Patient, setup.Chest, typeof(HeartComponent), out var hearts) && hearts.Count == 1,
                Is.True,
                "Donor heart should be installed after SurgeryInsertHeart.");
            Assert.That(entMan.GetComponent<PerishableComponent>(setup.Patient).RotAccumulator,
                Is.EqualTo(TimeSpan.Zero),
                "SurgerySpecialDamageChangeEffect should clear Rot and clamp the accumulator at zero.");
        });

        await RunSurgery(setup, CloseIncision);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            Assert.That(entMan.HasComponent<IncisionOpenComponent>(setup.Chest), Is.False);
            Assert.That(entMan.HasComponent<SkinRetractedComponent>(setup.Chest), Is.False);
            Assert.That(entMan.HasComponent<RibcageSawedComponent>(setup.Chest), Is.False);
            Assert.That(entMan.HasComponent<RibcageOpenComponent>(setup.Chest), Is.False);
        });
    }

    [Test]
    public async Task ReduceRotAccumulator_ClampsExcessAtZero()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var rot = entMan.System<RottingSystem>();
            var living = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            var rotting = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            entMan.EnsureComponent<RottingComponent>(rotting);

            rot.AddAccumulator(living, TimeSpan.FromMinutes(3));
            rot.AddAccumulator(rotting, TimeSpan.FromMinutes(3));
            rot.ReduceAccumulator(living, TimeSpan.FromDays(100));
            rot.ReduceAccumulator(rotting, TimeSpan.FromDays(100));

            Assert.That(entMan.GetComponent<PerishableComponent>(living).RotAccumulator,
                Is.EqualTo(TimeSpan.Zero),
                "Reducing rot without a RottingComponent must clamp the accumulator at zero.");
            Assert.That(entMan.GetComponent<PerishableComponent>(rotting).RotAccumulator,
                Is.EqualTo(TimeSpan.Zero),
                "Reducing rot while removing RottingComponent must clamp the accumulator at zero.");
        });
    }

    [Test]
    public async Task CyberneticLimbAttach_GeneratesChildAndKeepsOnAddEffects()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map, "JawsOfLifeLeftArm");

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();

            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Hand, BodyPartSymmetry.Left, out var hand), Is.True);
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Arm, BodyPartSymmetry.Left, out var arm), Is.True);

            // Setup shortcut: remove the old hand and arm so the attach surgery can run.
            // The actual reattachment below goes through the real BUI/doafter path.
            Assert.That(bodySys.RemoveOrgan(hand), Is.True);
            Assert.That(bodySys.RemoveOrgan(arm), Is.True);
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Arm, BodyPartSymmetry.Left, out _), Is.False,
                "Left arm should be missing before attachment.");
        });

        await Pair.RunTicksSync(10);
        await RunSurgery(setup, OpenIncision);
        await RunSurgery(setup, new EntProtoId("SurgeryAttachLeftArm"));

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();

            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Arm, BodyPartSymmetry.Left, out var arm), Is.True,
                "Cybernetic arm should be attached.");
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Hand, BodyPartSymmetry.Left, out var hand), Is.True,
                "GenerateChildPart should create the cybernetic hand.");
            Assert.That(entMan.GetComponent<MetaDataComponent>(hand).EntityPrototype?.ID,
                Is.EqualTo("LeftHandCybernetic"));

            Assert.That(entMan.HasComponent<VisualOrganComponent>(arm), Is.True,
                "Cybernetic arm must carry a VisualOrgan for the nubody visual system.");
            Assert.That(entMan.HasComponent<VisualOrganComponent>(hand), Is.True,
                "Generated cybernetic hand must carry a VisualOrgan.");
            Assert.That(entMan.HasComponent<PryingComponent>(setup.Patient), Is.True,
                "Jaws of Life OnAdd effect should be migrated from BodyPart to the Organ component.");
            Assert.That(entMan.HasComponent<UseDelayComponent>(setup.Patient), Is.True);
        });
    }

    [Test]
    public async Task CyberneticLimbDetachAndReattach_PreservesSingleChild()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map, "JawsOfLifeLeftArm");

        await Server.WaitPost(() =>
        {
            var bodySys = Server.EntMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Hand, BodyPartSymmetry.Left, out var hand), Is.True);
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Arm, BodyPartSymmetry.Left, out var arm), Is.True);
            Assert.That(bodySys.RemoveOrgan(hand), Is.True);
            Assert.That(bodySys.RemoveOrgan(arm), Is.True);
        });

        await Pair.RunTicksSync(10);
        await RunSurgery(setup, OpenIncision);
        await RunSurgery(setup, new EntProtoId("SurgeryAttachLeftArm"));

        EntityUid attachedArm = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.System<BkmBodySharedSystem>().TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Arm, BodyPartSymmetry.Left, out attachedArm), Is.True);
        });

        // Open the arm itself and remove it through surgery, then put the detached bundle back.
        await RunSurgery(setup, OpenIncision, target: attachedArm);
        await RunSurgery(setup, new EntProtoId("SurgeryRemovePart"), target: attachedArm);

        await Server.WaitAssertion(() =>
        {
            var bodySys = Server.EntMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Arm, BodyPartSymmetry.Left, out _), Is.False);
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Hand, BodyPartSymmetry.Left, out _), Is.False,
                "Generated child hand should be detached together with its arm.");
        });

        await RunSurgery(setup, new EntProtoId("SurgeryAttachLeftArm"));

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Arm, BodyPartSymmetry.Left, out var arm), Is.True);
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Hand, BodyPartSymmetry.Left, out var hand), Is.True,
                $"Generated hand missing after arm reattach. " +
                $"GenerateChildPart={entMan.GetComponent<GenerateChildPartComponent>(arm).ChildPart}, " +
                $"active={entMan.GetComponent<GenerateChildPartComponent>(arm).Active}");
            Assert.That(entMan.GetComponent<MetaDataComponent>(hand).EntityPrototype?.ID,
                Is.EqualTo("LeftHandCybernetic"));
            Assert.That(entMan.HasComponent<OrganComponent>(hand), Is.True);
            Assert.That(entMan.HasComponent<PryingComponent>(setup.Patient), Is.True,
                "Reattaching the cybernetic arm should restore its OnAdd effects.");
        });
    }

    [Test]
    public async Task CyberneticLimbAttach_AffixClearsGeneratedChildReattachFlag()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map, "JawsOfLifeLeftArm");

        await Server.WaitPost(() =>
        {
            var bodySys = Server.EntMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Hand, BodyPartSymmetry.Left, out var hand), Is.True);
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Arm, BodyPartSymmetry.Left, out var arm), Is.True);

            Assert.That(bodySys.RemoveOrgan(hand), Is.True);
            Assert.That(bodySys.RemoveOrgan(arm), Is.True);
        });

        await Pair.RunTicksSync(10);
        await RunSurgery(setup, OpenIncision);
        await RunSurgery(setup, new EntProtoId("SurgeryAttachLeftArm"));

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var surgerySys = entMan.System<SurgerySystem>();

            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Arm, BodyPartSymmetry.Left, out var arm), Is.True,
                "Cybernetic arm should be attached.");
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Hand, BodyPartSymmetry.Left, out var hand), Is.True,
                "GenerateChildPart should create the cybernetic hand.");

            Assert.That(entMan.HasComponent<OrganReattachedComponent>(arm), Is.False,
                "The affixed arm should not keep OrganReattachedComponent.");
            Assert.That(entMan.HasComponent<OrganReattachedComponent>(hand), Is.False,
                "The generated hand should not keep OrganReattachedComponent after the arm is affixed.");

            // SurgeryPartRemovedCondition accepts a present part only while it is flagged as
            // reattached. With the flag cleared, Attach Left Arm must no longer be offered for an
            // arm that is already there.
            var attachArm = surgerySys.GetSingleton(new EntProtoId("SurgeryAttachLeftArm"))!.Value;
            var validEv = new SurgeryValidEvent(setup.Patient, setup.Chest);
            entMan.EventBus.RaiseLocalEvent(attachArm, ref validEv);
            Assert.That(validEv.Cancelled, Is.True,
                "SurgeryAttachLeftArm must be invalid when ArmLeft is already attached.");
        });
    }

    [Test]
    public async Task PizzaArm_AttachesAndCompletesSurgery()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map, "PizzaLeftArm");

        await Server.WaitPost(() =>
        {
            var bodySys = Server.EntMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Hand, BodyPartSymmetry.Left, out var hand), Is.True);
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Arm, BodyPartSymmetry.Left, out var arm), Is.True);
            Assert.That(bodySys.RemoveOrgan(hand), Is.True);
            Assert.That(bodySys.RemoveOrgan(arm), Is.True);
        });

        await Pair.RunTicksSync(10);
        await RunSurgery(setup, OpenIncision);
        await RunSurgery(setup, new EntProtoId("SurgeryAttachLeftArm"));

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Arm, BodyPartSymmetry.Left, out var arm), Is.True,
                "Pizza arm should be attached.");
            Assert.That(entMan.GetComponent<MetaDataComponent>(arm).EntityPrototype?.ID,
                Is.EqualTo("PizzaLeftArm"));
            Assert.That(entMan.HasComponent<OrganComponent>(arm), Is.True,
                "Attached pizza arm must have an organ component.");
            Assert.That(entMan.HasComponent<OrganReattachedComponent>(arm), Is.False,
                "Affix step should clear the reattached flag on the pizza arm.");
        });
    }

    [Test]
    public async Task CyberneticLeg_AttachesAndCompletesSurgery()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map, "SpeedLeftLeg");

        await Server.WaitPost(() =>
        {
            var bodySys = Server.EntMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Foot, BodyPartSymmetry.Left, out var foot), Is.True);
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Leg, BodyPartSymmetry.Left, out var leg), Is.True);
            Assert.That(bodySys.RemoveOrgan(foot), Is.True);
            Assert.That(bodySys.RemoveOrgan(leg), Is.True);
        });

        await Pair.RunTicksSync(10);
        await RunSurgery(setup, OpenIncision);
        await RunSurgery(setup, new EntProtoId("SurgeryAttachLeftLeg"));

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Leg, BodyPartSymmetry.Left, out var leg), Is.True,
                "Cybernetic leg should be attached.");
            Assert.That(entMan.GetComponent<MetaDataComponent>(leg).EntityPrototype?.ID,
                Is.EqualTo("SpeedLeftLeg"));
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Foot, BodyPartSymmetry.Left, out var foot), Is.True,
                "GenerateChildPart should create the cybernetic foot.");
            Assert.That(entMan.GetComponent<MetaDataComponent>(foot).EntityPrototype?.ID,
                Is.EqualTo("LeftFootCybernetic"));
            Assert.That(entMan.HasComponent<OrganReattachedComponent>(leg), Is.False,
                "Affix step should clear the reattached flag on the cybernetic leg.");
        });
    }

    [Test]
    public async Task MissingLeftHand_IsReattachableOnHumanoid()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);

        await Server.WaitPost(() =>
        {
            var bodySys = Server.EntMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Hand, BodyPartSymmetry.Left, out var hand), Is.True);
            Assert.That(bodySys.RemoveOrgan(hand), Is.True);
        });

        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var surgerySys = entMan.System<SurgerySystem>();
            var bodySys = entMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Arm, BodyPartSymmetry.Left, out var arm), Is.True);

            var attachHand = surgerySys.GetSingleton(new EntProtoId("SurgeryAttachLeftHand"))!.Value;
            var handEv = new SurgeryValidEvent(setup.Patient, arm);
            entMan.EventBus.RaiseLocalEvent(attachHand, ref handEv);
            Assert.That(handEv.Cancelled, Is.False,
                "A humanoid missing HandLeft must be able to reattach that hand.");

            var attachHands = surgerySys.GetSingleton(new EntProtoId("SurgeryAttachHands"))!.Value;
            var aggregateEv = new SurgeryValidEvent(setup.Patient, setup.Chest);
            entMan.EventBus.RaiseLocalEvent(attachHands, ref aggregateEv);
            Assert.That(aggregateEv.Cancelled, Is.True,
                "The aggregate both-hands operation must stay filtered for humanoids with HandLeft/HandRight.");
        });
    }

    [Test]
    public async Task DestroyedDetachedArm_CannotBeReattached()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);
        EntityUid arm = default;

        await RunSurgery(setup, OpenIncision);

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Arm, BodyPartSymmetry.Left, out arm), Is.True);
            Assert.That(bodySys.RemoveOrgan(arm), Is.True);
            entMan.EnsureComponent<DestroyedOrganComponent>(arm);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(setup.Surgeon, arm), Is.True);
        });

        await Server.WaitPost(() =>
        {
            var msg = new SurgeryStepChosenBuiMsg(
                Server.EntMan.GetNetEntity(setup.Chest),
                new EntProtoId("SurgeryAttachLeftArm"),
                new EntProtoId("SurgeryStepInsertFeature"),
                false)
            {
                Entity = Server.EntMan.GetNetEntity(setup.Patient),
                Actor = setup.Surgeon,
                UiKey = SurgeryUIKey.Key,
            };
            Server.EntMan.EventBus.RaiseLocalEvent(setup.Patient, msg);
        });

        await Pair.RunTicksSync(300);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            Assert.That(entMan.HasComponent<DestroyedOrganComponent>(arm), Is.True);
            Assert.That(entMan.System<BkmBodySharedSystem>().TryGetWoundableTargetByType(
                    setup.Patient, BodyPartType.Arm, BodyPartSymmetry.Left, out _),
                Is.False,
                "A destroyed arm must not be reattached even when its insert-feature step is chosen.");
        });
    }

    [Test]
    public async Task SurgeryPainExpiry_DoesNotReopenCompletedIncision()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);
        var surgerySys = Server.EntMan.System<SurgerySystem>();
        var incisionStep = new EntProtoId("SurgeryStepOpenIncisionScalpel");
        var retractStep = new EntProtoId("SurgeryStepRetractSkin");
        EntityUid surgeryEnt = default;
        SurgeryComponent surgeryComp = default!;

        await Server.WaitAssertion(() =>
        {
            surgeryEnt = surgerySys.GetSingleton(OpenIncision)!.Value;
            surgeryComp = Server.EntMan.GetComponent<SurgeryComponent>(surgeryEnt);
            Assert.That(surgerySys.IsStepComplete(setup.Patient, setup.Chest, incisionStep, surgeryEnt), Is.False,
                "The incision step must not be complete before the cut is made.");
        });

        await RunSurgery(setup, OpenIncision);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            Assert.That(entMan.HasComponent<IncisionOpenComponent>(setup.Chest), Is.True);
            Assert.That(entMan.HasComponent<SkinRetractedComponent>(setup.Chest), Is.True);

            var nerveEnt = entMan.System<ConsciousnessSystem>().GetNerveSystem(setup.Patient);
            Assert.That(nerveEnt, Is.Not.Null, "Patient should have a nerve system.");
            Assert.That(entMan.System<ServerPainSystem>().TryRemovePainModifier(
                    nerveEnt!.Value,
                    setup.Chest,
                    "SurgeryPain"),
                Is.True,
                "The completed incision step should have added SurgeryPain.");

            Assert.That(surgerySys.IsStepComplete(setup.Patient, setup.Chest, incisionStep, surgeryEnt), Is.True,
                "The temporary SurgeryPain modifier expiring must not reopen the completed incision step.");
            Assert.That(surgerySys.PreviousStepsComplete(setup.Patient, setup.Chest,
                    (surgeryEnt, surgeryComp), retractStep),
                Is.True,
                "PreviousStepsComplete must stay true after SurgeryPain expires.");
            Assert.That(surgerySys.IsStepComplete(setup.Patient, setup.Chest, retractStep, surgeryEnt), Is.True);
        });
    }

    [Test]
    public async Task LobotomyAndMendBrain_ThroughRealDoAfter_ChangeOrganIntegrity()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map, "Drill");
        var lobotomy = new EntProtoId("SurgeryLobotomize");
        var mendBrain = new EntProtoId("SurgeryMendBrainTissue");
        var lobotomyStep = new EntProtoId("SurgeryStepLobotomize");
        var mendBrainStep = new EntProtoId("SurgeryStepMendBrainTissue");
        var surgerySys = Server.EntMan.System<SurgerySystem>();
        EntityUid head = default;

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.System<BkmBodySharedSystem>().TryGetWoundableTargetByType(
                    setup.Patient, BodyPartType.Head, null, out head),
                Is.True,
                "Patient should have a head target.");
        });

        await RunSurgery(setup, OpenIncision, head);
        await RunSurgery(setup, lobotomy, head);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.System<BodySystem>().TryGetOrganByCategory(
                    setup.Patient, "Brain", out var brain),
                Is.True);
            Assert.That(brain.Comp.OrganIntegrity, Is.EqualTo(brain.Comp.IntegrityCap - FixedPoint2.New(10)),
                "Lobotomy through the real DoAfter path must damage the brain by 10 integrity.");

            var surgeryEnt = surgerySys.GetSingleton(lobotomy)!.Value;
            Assert.That(surgerySys.IsStepComplete(setup.Patient, head, lobotomyStep, surgeryEnt), Is.True,
                "Lobotomy step must complete after the DoAfter applied its organ damage.");
        });

        await RunSurgery(setup, mendBrain, head);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.System<BodySystem>().TryGetOrganByCategory(
                    setup.Patient, "Brain", out var brain),
                Is.True);
            Assert.That(brain.Comp.OrganIntegrity, Is.EqualTo(brain.Comp.IntegrityCap),
                "Mend brain tissue through the real DoAfter path must restore brain integrity.");
            Assert.That(surgerySys.IsStepComplete(
                    setup.Patient, head, mendBrainStep, surgerySys.GetSingleton(mendBrain)!.Value),
                Is.True,
                "Mend brain tissue should complete after restoring integrity.");

            var nerveEnt = Server.EntMan.System<ConsciousnessSystem>().GetNerveSystem(setup.Patient);
            Assert.That(nerveEnt, Is.Not.Null);
            Assert.That(Server.EntMan.System<ServerPainSystem>().TryRemovePainModifier(
                    nerveEnt!.Value,
                    head,
                    "SurgeryPain"),
                Is.True,
                "Mend brain tissue should have added SurgeryPain.");
            Assert.That(surgerySys.IsStepComplete(
                    setup.Patient, head, mendBrainStep, surgerySys.GetSingleton(mendBrain)!.Value),
                Is.True,
                "The temporary SurgeryPain expiry must not reopen the completed mend step.");
            Assert.That(surgerySys.IsStepComplete(
                    setup.Patient, head, lobotomyStep, surgerySys.GetSingleton(lobotomy)!.Value),
                Is.False,
                "After the brain heals, a new lobotomy must be required again.");
        });
    }

    [Test]
    public async Task ForcedSleepingPatient_DoesNotGetSurgeryPain()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            Assert.That(entMan.System<StatusEffectsSystem>().TrySetStatusEffectDuration(
                    setup.Patient, "StatusEffectForcedSleeping", TimeSpan.FromSeconds(60)),
                Is.True);
            Assert.That(entMan.System<StatusEffectsSystem>().HasStatusEffect(
                    setup.Patient, "StatusEffectForcedSleeping"),
                Is.True);
        });

        await RunSurgery(setup, OpenIncision);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var nerveSys = entMan.System<ConsciousnessSystem>().GetNerveSystem(setup.Patient);
            Assert.That(nerveSys, Is.Not.Null);
            Assert.That(entMan.System<ServerPainSystem>().TryGetPainModifier(
                    nerveSys!.Value.Owner,
                    setup.Chest,
                    "SurgeryPain",
                    out _),
                Is.False,
                "A patient under forced sleep must not receive SurgeryPain.");
        });
    }

    [Test]
    public async Task DelayedForcedSleepingPatient_GetsSurgeryPain()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);

        await Server.WaitAssertion(() =>
        {
            var statusEffects = Server.EntMan.System<StatusEffectsSystem>();
            Assert.That(statusEffects.TrySetStatusEffectDuration(
                    setup.Patient,
                    "StatusEffectForcedSleeping",
                    TimeSpan.FromMinutes(10),
                    delay: TimeSpan.FromMinutes(5)),
                Is.True);
            Assert.That(statusEffects.HasStatusEffect(setup.Patient, "StatusEffectForcedSleeping"), Is.True,
                "The delayed effect should already be present in the status effect container.");
        });

        await RunSurgery(setup, OpenIncision);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var nerveSys = entMan.System<ConsciousnessSystem>().GetNerveSystem(setup.Patient);
            Assert.That(nerveSys, Is.Not.Null);
            Assert.That(entMan.System<ServerPainSystem>().TryGetPainModifier(
                    nerveSys!.Value.Owner,
                    setup.Chest,
                    "SurgeryPain",
                    out _),
                Is.True,
                "A delayed forced-sleep effect must not suppress SurgeryPain before it is applied.");
        });
    }

    [Test]
    public async Task DeadBody_DoesNotSkipOrganDamageSteps()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);
        var lobotomy = new EntProtoId("SurgeryLobotomize");
        var mendBrain = new EntProtoId("SurgeryMendBrainTissue");
        var lobotomyStep = new EntProtoId("SurgeryStepLobotomize");
        var mendBrainStep = new EntProtoId("SurgeryStepMendBrainTissue");

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var surgerySys = entMan.System<SurgerySystem>();
            var bodySys = entMan.System<BodySystem>();
            var woundableSys = entMan.System<BkmBodySharedSystem>();
            var trauma = entMan.System<ServerTraumaSystem>();
            var mobState = entMan.System<MobStateSystem>();

            Assert.That(woundableSys.TryGetWoundableTargetByType(
                    setup.Patient, BodyPartType.Head, null, out var head),
                Is.True);
            Assert.That(bodySys.TryGetOrganByCategory(setup.Patient, "Brain", out var brain), Is.True);

            mobState.ChangeMobState(setup.Patient, MobState.Dead);
            Assert.That(mobState.IsDead(setup.Patient), Is.True);

            Assert.That(surgerySys.IsStepComplete(
                    setup.Patient,
                    head,
                    lobotomyStep,
                    surgerySys.GetSingleton(lobotomy)!.Value),
                Is.False,
                "A dead patient with an intact brain must not have the lobotomy step already completed.");

            Assert.That(trauma.TryAddOrganDamageModifier(
                    brain,
                    FixedPoint2.New(10),
                    brain,
                    "dead-body-organ-damage-step-test",
                    brain.Comp),
                Is.True);
            Assert.That(surgerySys.IsStepComplete(
                    setup.Patient,
                    head,
                    mendBrainStep,
                    surgerySys.GetSingleton(mendBrain)!.Value),
                Is.False,
                "A dead patient with a damaged brain must not have the mend step already completed.");

            Assert.That(trauma.TryRemoveOrganDamageModifier(
                    brain,
                    brain,
                    "dead-body-organ-damage-step-test",
                    brain.Comp),
                Is.True);
            Assert.That(surgerySys.IsStepComplete(
                    setup.Patient,
                    head,
                    mendBrainStep,
                    surgerySys.GetSingleton(mendBrain)!.Value),
                Is.True,
                "Mend brain tissue should complete on a dead patient once brain integrity is restored.");
        });
    }

    [Test]
    public async Task BleedingTreatmentStep_SpendsAmountAcrossWounds()
    {
        // Keep automatic vascular rolls from turning these surface wounds into
        // deep-vessel injuries, which the clamp step repairs completely.
        await OverrideCVar(Side.Server, CCVars.ArteryHitChance, 0f);
        await OverrideCVar(Side.Server, CCVars.VeinHitChance, 0f);

        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);
        var surgerySys = Server.EntMan.System<SurgerySystem>();
        var woundSys = Server.EntMan.System<WoundSystem>();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Chest, null, out var chest), Is.True);

            Assert.That(woundSys.TryInduceWound(chest, "Blunt", FixedPoint2.New(20), out var first), Is.True);
            Assert.That(woundSys.TryInduceWound(chest, "Slash", FixedPoint2.New(20), out var second), Is.True);

            var firstBleed = entMan.GetComponent<BleedInflicterComponent>(first!.Value.Owner);
            var secondBleed = entMan.GetComponent<BleedInflicterComponent>(second!.Value.Owner);
            firstBleed.BleedingAmountRaw = FixedPoint2.New(10);
            firstBleed.IsBleeding = true;
            secondBleed.BleedingAmountRaw = FixedPoint2.New(10);
            secondBleed.IsBleeding = true;
        });

        await Server.WaitPost(() =>
        {
            var stepEnt = surgerySys.GetSingleton(new EntProtoId("SurgeryStepClampBleeders"))!.Value;
            var surgeryEnt = surgerySys.GetSingleton(new EntProtoId("SurgeryStopBloodOutput"))!.Value;
            var ev = new SurgeryStepEvent(
                setup.Surgeon,
                setup.Patient,
                setup.Chest,
                new List<EntityUid>(),
                surgeryEnt);
            Server.EntMan.EventBus.RaiseLocalEvent(stepEnt, ref ev);
        });

        await Server.WaitAssertion(() =>
        {
            var total = woundSys.GetWoundableWounds(setup.Chest)
                .Select(wound => Server.EntMan.GetComponent<BleedInflicterComponent>(wound.Owner).BleedingAmountRaw)
                .Aggregate(FixedPoint2.Zero, (current, value) => current + value);
            Assert.That(total, Is.EqualTo(FixedPoint2.New(18)),
                "A step with Amount=2 must spend exactly 2 bleeding across the two 10-point wounds.");
        });
    }

    [Test]
    public async Task ArachneGraftDamage_TargetsOperatedOrganInsteadOfChest()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);
        EntityUid abdomen = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            abdomen = entMan.SpawnAtPosition("OrganArachneClassicAbdomen", map.GridCoords);
            Assert.That(bodySys.InsertOrganIntoBody(setup.Patient, abdomen), Is.True);

            var damage = new DamageSpecifier
            {
                DamageDict =
                {
                    ["Piercing"] = FixedPoint2.New(10),
                },
            };
            var ev = new SurgeryStepDamageEvent(
                setup.Surgeon,
                setup.Patient,
                abdomen,
                EntityUid.Invalid,
                damage,
                1f);
            entMan.EventBus.RaiseLocalEvent(setup.Patient, ref ev);
        });

        await Server.WaitAssertion(() =>
        {
            var woundSys = Server.EntMan.System<WoundSystem>();
            Assert.That(woundSys.GetWoundableSeverityPoint(abdomen), Is.GreaterThan(FixedPoint2.Zero),
                "Positive surgery damage should land on the operated Arachne organ.");
            Assert.That(woundSys.GetWoundableSeverityPoint(setup.Chest), Is.EqualTo(FixedPoint2.Zero),
                "Arachne graft surgery damage must not fall back to the chest.");
        });
    }

    [Test]
    public async Task TendWoundsOnRetractedChest_PreservesOpenIncision()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map, "OmnimedTool");

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            entMan.System<DamageableSystem>().ChangeDamage(
                setup.Patient,
                new DamageSpecifier { DamageDict = { ["Blunt"] = FixedPoint2.New(4) } },
                targetPart: TargetBodyPart.Chest);
        });

        await RunSurgery(setup, OpenIncision);
        await RunSurgery(setup, new EntProtoId("SurgeryTendWoundsBrute"));

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            Assert.That(entMan.HasComponent<IncisionOpenComponent>(setup.Chest), Is.True,
                "Tend Wounds must not close a fully retracted incision.");
            Assert.That(entMan.HasComponent<SkinRetractedComponent>(setup.Chest), Is.True);
            Assert.That(entMan.HasComponent<TendWoundSealPerformedComponent>(setup.Chest), Is.True,
                "The seal step must actually have executed, not merely been considered complete.");

            var surgerySys = Server.EntMan.System<SurgerySystem>();
            var openIncision = surgerySys.GetSingleton(OpenIncision)!.Value;
            Assert.That(surgerySys.IsSurgeryStepsComplete(setup.Patient, setup.Chest, openIncision), Is.True,
                "An open retracted chest must still satisfy the Open Incision requirement for attaching limbs.");
        });
    }
}
