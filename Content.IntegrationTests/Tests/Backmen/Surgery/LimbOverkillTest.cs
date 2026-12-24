using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Backmen.Surgery.Trauma.Systems;
using Content.Shared.Backmen.Body;
using Content.Shared.Backmen.Body.OrganRelations;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery.Traumas.Components;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Backmen.Surgery.Wounds;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Backmen.Surgery.Wounds.Systems;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Body.Part;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests.Backmen.Surgery;

/// <summary>
/// A single hit far above a limb's integrity cap tears the limb off, while ordinary hits,
/// accumulated small hits, non-limb parts and reduced damage must not.
/// </summary>
[TestFixture]
public sealed class LimbOverkillTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private sealed class Setup
    {
        public EntityUid Patient;
        public EntityUid Chest;
        public EntityUid Arm;
        public EntityUid RightArm;
        public EntityUid Hand;
        public EntityUid Leg;
        public EntityUid Foot;
    }

    private async Task<Setup> CreateSetup(TestMapData map)
    {
        var setup = new Setup();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();

            setup.Patient = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Chest, null, out setup.Chest), Is.True,
                "Patient should have a chest.");
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Arm, BodyPartSymmetry.Left, out setup.Arm), Is.True,
                "Patient should have a left arm.");
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Arm, BodyPartSymmetry.Right, out setup.RightArm), Is.True,
                "Patient should have a right arm.");
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Hand, BodyPartSymmetry.Left, out setup.Hand), Is.True,
                "Patient should have a left hand.");
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Leg, BodyPartSymmetry.Left, out setup.Leg), Is.True,
                "Patient should have a left leg.");
            Assert.That(bodySys.TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Foot, BodyPartSymmetry.Left, out setup.Foot), Is.True,
                "Patient should have a left foot.");
        });

        await Pair.RunTicksSync(5);
        return setup;
    }

    private static DamageSpecifier Damage(string type, FixedPoint2 amount)
    {
        return new DamageSpecifier { DamageDict = { [type] = amount } };
    }

    private static bool TryGetDetachedBundle(IEntityManager entMan, EntityUid limb, out EntityUid bundle)
    {
        bundle = default;
        var containers = entMan.System<SharedContainerSystem>();

        if (!containers.TryGetContainingContainer(limb, out var container)
            || !entMan.HasComponent<BkmDetachedBodyComponent>(container.Owner))
        {
            return false;
        }

        bundle = container.Owner;
        return true;
    }

    private static void AssertStillAttached(IEntityManager entMan, EntityUid limb, string message)
    {
        Assert.That(entMan.EntityExists(limb), Is.True, message);
        Assert.That(entMan.HasComponent<DestroyedOrganComponent>(limb), Is.False, message);
        Assert.That(entMan.GetComponent<WoundableComponent>(limb).WoundableSeverity,
            Is.Not.EqualTo(WoundableSeverity.Loss), message);
        Assert.That(TryGetDetachedBundle(entMan, limb, out _), Is.False, message);
    }

    /// <summary>
    /// Trauma rolls are random and mostly irrelevant to overkill; drop them so repeated small
    /// hits can only exercise the overkill threshold.
    /// </summary>
    private static void ClearTraumaInflicters(IEntityManager entMan, EntityUid limb)
    {
        var woundSys = entMan.System<WoundSystem>();
        var woundable = entMan.GetComponent<WoundableComponent>(limb);

        foreach (var wound in woundSys.GetWoundableWounds(limb, woundable).ToList())
            entMan.RemoveComponent<TraumaInflicterComponent>(wound.Owner);
    }

    private static void AssertSeveredWithDestroyedOrgan(IEntityManager entMan, EntityUid limb, string message)
    {
        Assert.That(TryGetDetachedBundle(entMan, limb, out var bundle), Is.True, message);
        Assert.That(entMan.GetComponent<BkmDetachedBodyComponent>(bundle).RootOrgan, Is.EqualTo(limb), message);
        Assert.That(entMan.HasComponent<DestroyedOrganComponent>(limb), Is.True, message);
        Assert.That(entMan.GetComponent<WoundableComponent>(limb).WoundableSeverity,
            Is.EqualTo(WoundableSeverity.Loss), message);

        // The limb must have been amputated through the regular API exactly once.
        var bundlesRootedAtLimb = 0;
        var bundles = entMan.EntityQueryEnumerator<BkmDetachedBodyComponent>();
        while (bundles.MoveNext(out _, out var detached))
        {
            if (detached.RootOrgan == limb)
                bundlesRootedAtLimb++;
        }

        Assert.That(bundlesRootedAtLimb, Is.EqualTo(1), message);
    }

    [Test]
    public async Task DirectOverkill_SeversArm_AndMarksItDestroyed()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var damageable = entMan.System<DamageableSystem>();

            damageable.ChangeDamage(setup.Arm, Damage("Piercing", FixedPoint2.New(50)), ignoreResistances: true);

            AssertSeveredWithDestroyedOrgan(entMan, setup.Arm,
                "A 50 piercing hit must tear off a 35-cap left arm (threshold 45.5).");
            Assert.That(entMan.System<BkmBodySharedSystem>().TryGetWoundableTargetByType(
                setup.Patient, BodyPartType.Arm, BodyPartSymmetry.Left, out _), Is.False,
                "The severed arm must no longer be part of the patient's body.");
        });
    }

    [Test]
    public async Task OrdinaryAndSubThresholdHits_DoNotSeverArm()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var damageable = entMan.System<DamageableSystem>();

            // Ordinary pistol round. A second hit on the same limb could roll a random
            // bone/dismemberment trauma, so the sub-threshold hit goes to the other arm.
            damageable.ChangeDamage(setup.Arm, Damage("Piercing", FixedPoint2.New(16)), ignoreResistances: true);
            AssertStillAttached(entMan, setup.Arm, "A 16 piercing hit must not tear off an arm.");

            // .308: just under the arm's 1.3 * 35 = 45.5 threshold.
            damageable.ChangeDamage(setup.RightArm, Damage("Piercing", FixedPoint2.New(45)), ignoreResistances: true);
            AssertStillAttached(entMan, setup.RightArm,
                "45 piercing is below the arm's 45.5 overkill threshold and must not tear it off.");
        });
    }

    [Test]
    public async Task ThresholdScalesWithIntegrityCap_HandSeveredWhileArmIntact()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var damageable = entMan.System<DamageableSystem>();

            var armCap = entMan.GetComponent<WoundableComponent>(setup.Arm).IntegrityCap;
            var handCap = entMan.GetComponent<WoundableComponent>(setup.Hand).IntegrityCap;
            Assert.That((float) LimbOverkillSystem.GetOverkillThreshold(armCap), Is.EqualTo(45.5f).Within(0.02f),
                "Arm overkill threshold should be 1.3 * 35.");
            Assert.That((float) LimbOverkillSystem.GetOverkillThreshold(handCap), Is.EqualTo(35.1f).Within(0.02f),
                "Hand overkill threshold should be 1.3 * 27.");

            // 45 piercing is below the arm (45.5) but above the hand (35.1) threshold.
            damageable.ChangeDamage(setup.Arm, Damage("Piercing", FixedPoint2.New(45)), ignoreResistances: true);
            AssertStillAttached(entMan, setup.Arm, "The 35-cap arm must survive 45 piercing.");

            damageable.ChangeDamage(setup.Hand, Damage("Piercing", FixedPoint2.New(45)), ignoreResistances: true);
            AssertSeveredWithDestroyedOrgan(entMan, setup.Hand,
                "The 27-cap hand must be torn off by 45 piercing (threshold 35.1).");
        });
    }

    [Test]
    public async Task MixedDamageTotalling50InOneHit_SeversArm()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var damageable = entMan.System<DamageableSystem>();
            var damage = new DamageSpecifier
            {
                DamageDict =
                {
                    ["Blunt"] = FixedPoint2.New(17),
                    ["Heat"] = FixedPoint2.New(17),
                    ["Piercing"] = FixedPoint2.New(16),
                },
            };

            damageable.ChangeDamage(setup.Arm, damage, ignoreResistances: true);

            AssertSeveredWithDestroyedOrgan(entMan, setup.Arm,
                "A mixed 50-damage explosion hit must tear off a 35-cap left arm (threshold 45.5).");
        });
    }

    [Test]
    public async Task DismembermentLoss_IsNotDowngradedByLaterWoundUpdate()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var wounds = entMan.System<WoundSystem>();
            var trauma = entMan.System<ServerTraumaSystem>();

            Assert.That(wounds.TryInduceWound(setup.Arm, "Blunt", FixedPoint2.New(10), out var wound), Is.True);
            var woundEnt = wound!.Value;
            var inflicter = entMan.GetComponent<TraumaInflicterComponent>(woundEnt.Owner);

            Assert.That(trauma.TryApplyTraumas(
                (setup.Arm, entMan.GetComponent<WoundableComponent>(setup.Arm)),
                (woundEnt.Owner, inflicter),
                new[] { TraumaType.Dismemberment },
                FixedPoint2.New(10)), Is.True);
            Assert.That(entMan.GetComponent<WoundableComponent>(setup.Arm).WoundableSeverity,
                Is.EqualTo(WoundableSeverity.Loss));

            // Dismemberment can happen while another wound is still being applied. Its
            // trailing severity refresh must not resurrect the already detached limb.
            wounds.ApplyWoundSeverity(woundEnt.Owner, FixedPoint2.New(5), woundEnt.Comp);

            Assert.That(entMan.GetComponent<WoundableComponent>(setup.Arm).WoundableSeverity,
                Is.EqualTo(WoundableSeverity.Loss),
                "A later wound severity update must not downgrade a severed limb from Loss.");
        });
    }

    [Test]
    public async Task BodyRoutedOverkill_SeversArm()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var damageable = entMan.System<DamageableSystem>();

            // Bullets go through the body and pick the woundable via the consciousness damage handling.
            damageable.ChangeDamage(setup.Patient, Damage("Piercing", FixedPoint2.New(50)),
                targetPart: TargetBodyPart.LeftArm);

            AssertSeveredWithDestroyedOrgan(entMan, setup.Arm,
                "A 50 piercing body-routed hit to the left arm must tear it off.");
        });
    }

    [Test]
    public async Task BodyRoutedAccumulatedSmallHits_DoNotSeverArm()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var damageable = entMan.System<DamageableSystem>();

            // 5 x 16 = 80 accumulated damage, but no single hit reaches 45.5.
            for (var i = 0; i < 5; i++)
            {
                damageable.ChangeDamage(setup.Patient, Damage("Piercing", FixedPoint2.New(16)),
                    targetPart: TargetBodyPart.LeftArm);
                ClearTraumaInflicters(entMan, setup.Arm);
            }

            AssertStillAttached(entMan, setup.Arm,
                "Accumulated small hits must not be treated as a single overkill hit.");
        });
    }

    [Test]
    public async Task DamageReducedBelowThreshold_DoesNotSeverArm()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var damageable = entMan.System<DamageableSystem>();

            // ShockAbsorber scales Piercing to 0.7, so 50 piercing becomes 35: below 45.5.
            damageable.SetDamageModifierSetId(setup.Arm, "ShockAbsorber");
            damageable.ChangeDamage(setup.Arm, Damage("Piercing", FixedPoint2.New(50)));

            Assert.That(damageable.GetTotalDamage(setup.Arm),
                Is.EqualTo(FixedPoint2.New(35)),
                "The piercing modifier set should reduce the hit to 35.");
            AssertStillAttached(entMan, setup.Arm,
                "Damage reduced below the overkill threshold by a modifier set must not tear off the arm.");
        });
    }

    [Test]
    public async Task BigChestDamage_DoesNotAmputateChest()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var damageable = entMan.System<DamageableSystem>();

            // 100 blunt is above the overkill threshold (1.3 * 54 = 70.2) but below the
            // integrity-loss threshold of the chest, so only the new overkill path could remove it.
            damageable.ChangeDamage(setup.Chest, Damage("Blunt", FixedPoint2.New(100)), ignoreResistances: true);

            var bodySys = entMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.TryGetWoundableBodyPartInfo(setup.Chest, out _, out var partType, out _), Is.True,
                "The chest must stay on the patient after big damage.");
            Assert.That(partType, Is.EqualTo(BodyPartType.Chest));
            Assert.That(entMan.GetComponent<WoundableComponent>(setup.Chest).WoundableSeverity,
                Is.Not.EqualTo(WoundableSeverity.Loss));
            Assert.That(entMan.HasComponent<DestroyedOrganComponent>(setup.Chest), Is.False);
            Assert.That(TryGetDetachedBundle(entMan, setup.Chest, out _), Is.False,
                "Overkill amputation must only apply to limbs, never to the chest.");
        });
    }

    [Test]
    public async Task CancelledDirectHit_DoesNotSeverArm()
    {
        var map = await Pair.CreateTestMap();
        var setup = await CreateSetup(map);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var damageable = entMan.System<DamageableSystem>();

            // Godmode cancels the hit via BeforeDamageChangedEvent inside WoundSystem. No wound
            // is applied, so the overkill check must not see this 50-damage hit at all.
            entMan.EnsureComponent<GodmodeComponent>(setup.Patient);
            damageable.ChangeDamage(setup.Arm, Damage("Piercing", FixedPoint2.New(50)), ignoreResistances: true);

            AssertStillAttached(entMan, setup.Arm,
                "A hit cancelled by BeforeDamageChangedEvent must not tear off the arm.");
        });
    }
}
