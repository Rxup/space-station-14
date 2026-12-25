using Content.IntegrationTests.Fixtures;
using Content.Server.Body.Systems;
using Content.Shared.Backmen.Medical;
using Content.Shared.Backmen.Surgery.Consciousness.Components;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Body.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Medical;
using Content.Shared.Medical.Healing;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

/// <summary>
/// Guards the P1 blood-loss balance: the 0.50 lethal threshold must leave a real
/// Critical window, 400 blood must no longer be instantly fatal, and a single
/// blood pack must restore a meaningful amount.
/// </summary>
[TestFixture]
public sealed class BloodLossBalanceTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";
    private const float ReferenceBloodVolume = 600f;

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task BloodlossBoundary_310IsNotDead_290IsDead()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;

        await Server.WaitPost(() =>
        {
            human = Server.EntMan.SpawnAtPosition(MobHuman, map.GridCoords);
            SetBlood(human, 310f);
        });

        await Pair.RunTicksSync(100);

        await Server.WaitAssertion(() =>
        {
            Assert.That(BloodLevel(human) * ReferenceBloodVolume, Is.InRange(300f, 311f),
                "The patient should stay just above the 0.50 lethal boundary until the next blood-loss tick.");
            Assert.That(State(human), Is.EqualTo(MobState.Critical),
                "310/600 blood must leave a human in Critical, not Dead, at the 0.50 lethal threshold.");
            Assert.That(Server.EntMan.System<MobStateSystem>().IsDead(human), Is.False);
        });

        await Server.WaitPost(() =>
        {
            SetBlood(human, 290f);
        });

        await Pair.RunTicksSync(100);

        await Server.WaitAssertion(() =>
        {
            Assert.That(BloodLevel(human) * ReferenceBloodVolume, Is.LessThan(300f));
            Assert.That(State(human), Is.EqualTo(MobState.Dead),
                "290/600 blood is below the 0.50 lethal threshold and must kill the human.");
        });
    }

    [Test]
    public async Task BloodAt400_NoLongerDiesFromOldThreshold()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;

        await Server.WaitPost(() =>
        {
            human = Server.EntMan.SpawnAtPosition(MobHuman, map.GridCoords);
            SetBlood(human, 400f);
        });

        await Pair.RunTicksSync(100);

        await Server.WaitAssertion(() =>
        {
            var consciousness = Server.EntMan.GetComponent<ConsciousnessComponent>(human);
            Assert.That(BloodLevel(human) * ReferenceBloodVolume, Is.InRange(390f, 401f));
            Assert.That(State(human), Is.EqualTo(MobState.Alive),
                "400/600 blood was fatal at the old 0.67 threshold but must stay conscious at 0.50.");
            Assert.That(consciousness.Consciousness, Is.GreaterThan(consciousness.Threshold));
        });
    }

    [Test]
    public async Task Bloodpack_RestoresFiftyBloodPerUse()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;
        EntityUid healer = default;
        EntityUid pack = default;

        await Server.WaitPost(() =>
        {
            patient = Server.EntMan.SpawnAtPosition(MobHuman, map.GridCoords);
            healer = Server.EntMan.SpawnAtPosition(MobHuman, map.GridCoords);
            pack = Server.EntMan.Spawn("Bloodpack1");

            var healing = Server.EntMan.GetComponent<HealingComponent>(pack);
            Assert.That(healing.ModifyBloodLevel, Is.EqualTo(50f),
                "A blood pack should restore 50u of blood per use.");

            SetBlood(patient, 300f);

            var doAfterSys = Server.EntMan.System<SharedDoAfterSystem>();
            var medicalTargetSys = Server.EntMan.System<BackmenMedicalTargetSystem>();
            var healingEv = new HealingDoAfterEvent();
            if (medicalTargetSys.TryResolveHealTarget(patient, healer, healing, out var woundable, out _, out _))
                healingEv.TargetWoundable = Server.EntMan.GetNetEntity(woundable);

            var args = new DoAfterArgs(Server.EntMan, healer, TimeSpan.Zero, healingEv, patient, patient, pack)
            {
                EventTarget = patient,
                NeedHand = false,
                RequireCanInteract = false,
            };

            Assert.That(doAfterSys.TryStartDoAfter(args), Is.True,
                "A blood pack heal do-after should start on a low-blood human.");
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(BloodLevel(patient) * ReferenceBloodVolume, Is.EqualTo(350f).Within(4f),
                "One blood pack use should restore 50u (about 8.3% of a standard human's blood), allowing for natural regeneration ticks.");
            Assert.That(State(patient), Is.Not.EqualTo(MobState.Dead));
        });
    }

    [Test]
    public async Task BloodlossPool_IsHealedDirectlyAndByAirlossMedicine()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;

        await Server.WaitAssertion(() =>
        {
            human = Server.EntMan.SpawnAtPosition(MobHuman, map.GridCoords);

            var damageable = Server.EntMan.System<DamageableSystem>();
            var bloodlossType = Server.ProtoMan.Index<DamageTypePrototype>("Bloodloss");
            ProtoId<DamageTypePrototype> bloodlossId = "Bloodloss";
            damageable.SetDamage(human, new DamageSpecifier(bloodlossType, 10));

            damageable.TryChangeDamage(
                human,
                new DamageSpecifier(bloodlossType, -3),
                out _,
                ignoreResistances: true,
                interruptsDoAfters: false,
                targetPart: TargetBodyPart.All);

            Assert.That(damageable.GetAllDamage(human).DamageDict[bloodlossId],
                Is.EqualTo(FixedPoint2.New(7)),
                "Bloodloss healing sent with TargetBodyPart.All must reduce the body's Bloodloss pool.");

            damageable.HealEvenly(human, FixedPoint2.New(-3), "Airloss", targetPart: TargetBodyPart.All);

            Assert.That(damageable.GetAllDamage(human).DamageDict[bloodlossId],
                Is.EqualTo(FixedPoint2.New(4)),
                "Airloss group healing must include Bloodloss stored in the body damage pool.");

            damageable.TryChangeDamage(
                human,
                new DamageSpecifier(bloodlossType, -100),
                out _,
                ignoreResistances: true,
                interruptsDoAfters: false,
                targetPart: TargetBodyPart.All);

            Assert.That(damageable.GetAllDamage(human).DamageDict[bloodlossId],
                Is.EqualTo(FixedPoint2.Zero),
                "Healing the Bloodloss pool must clamp it at zero.");
        });
    }

    private float BloodLevel(EntityUid human)
    {
        var bloodstream = Server.EntMan.System<BloodstreamSystem>();
        var blood = Server.EntMan.GetComponent<BloodstreamComponent>(human);
        return bloodstream.GetBloodLevel((human, blood));
    }

    private MobState State(EntityUid human)
    {
        return Server.EntMan.GetComponent<MobStateComponent>(human).CurrentState;
    }

    private void SetBlood(EntityUid human, float volume)
    {
        var bloodstream = Server.EntMan.System<BloodstreamSystem>();
        var blood = Server.EntMan.GetComponent<BloodstreamComponent>(human);
        var current = bloodstream.GetBloodLevel((human, blood));
        var delta = (volume / ReferenceBloodVolume - current) * (float) blood.BloodReferenceSolution.Volume;
        Assert.That(bloodstream.TryModifyBloodLevel((human, blood), delta), Is.True);
    }

}
