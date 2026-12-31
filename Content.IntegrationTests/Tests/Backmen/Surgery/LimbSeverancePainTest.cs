using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Backmen.Surgery.Pain.Systems;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery.Consciousness.Systems;
using Content.Shared.Backmen.Surgery.Pain;
using Content.Shared.Backmen.Surgery.Pain.Components;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Body.Part;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Backmen.Surgery;

[TestFixture]
public sealed class LimbSeverancePainTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task OverkillLimb_LeavesPhantomPainOnNerveSystem()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;
        EntityUid arm = default;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            patient = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            Assert.That(bodySys.TryGetWoundableTargetByType(
                patient, BodyPartType.Arm, BodyPartSymmetry.Left, out arm), Is.True);
        });

        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var nerveSys = entMan.System<ConsciousnessSystem>().GetNerveSystem(patient);
            Assert.That(nerveSys, Is.Not.Null);
            var nerve = nerveSys!.Value.Comp;

            var damage = new DamageSpecifier { DamageDict = { ["Piercing"] = FixedPoint2.New(50) } };
            entMan.System<DamageableSystem>().ChangeDamage(patient, damage, targetPart: TargetBodyPart.LeftArm);

            var bodySys = entMan.System<BkmBodySharedSystem>();
            Assert.That(bodySys.TryGetWoundableTargetByType(
                patient, BodyPartType.Arm, BodyPartSymmetry.Left, out _), Is.False,
                "A 50 piercing hit must sever the left arm.");

            var painSys = entMan.System<ServerPainSystem>();
            Assert.That(painSys.TryGetPainModifier(
                nerveSys!.Value.Owner, nerve.RootNerve, "PhantomPain", out var phantomPain, nerve), Is.True,
                "Severed limb must leave phantom pain.");
            Assert.That(phantomPain!.Value.Change, Is.GreaterThanOrEqualTo(FixedPoint2.New(35)),
                "Phantom pain must carry over the pain of the severed limb.");

            var keys = nerve.Modifiers.Keys.Select(key => (key.Item1, key.Item2)).ToArray();
            Assert.That(keys.Any(key => key.Item2 == "PhantomPain"), Is.True,
                $"Severed limb must leave phantom pain. Keys: {string.Join(", ", keys)}. Pain: {nerve.Pain}");
            Assert.That(nerve.Pain, Is.GreaterThan(FixedPoint2.Zero));
        });

        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var nerveSys = entMan.System<ConsciousnessSystem>().GetNerveSystem(patient);
            Assert.That(nerveSys, Is.Not.Null);
            var nerve = nerveSys!.Value.Comp;
            Assert.That(nerve.Modifiers.Keys.Any(key => key.Item2 == "PhantomPain"), Is.True,
                $"Phantom pain must persist after the hit. Pain: {nerve.Pain}");
            Assert.That(nerve.Pain, Is.GreaterThan(FixedPoint2.Zero));
        });
    }

    [Test]
    public async Task SecondSeveranceAccumulatesPhantomPain()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;

        await Server.WaitAssertion(() =>
        {
            patient = Server.EntMan.SpawnAtPosition("MobHuman", map.GridCoords);
        });

        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var painSys = entMan.System<ServerPainSystem>();
            var nerveSys = entMan.System<ConsciousnessSystem>().GetNerveSystem(patient);
            Assert.That(nerveSys, Is.Not.Null);

            Assert.That(bodySys.TryGetWoundableTargetByType(
                patient, BodyPartType.Arm, BodyPartSymmetry.Left, out var leftArm), Is.True);
            Assert.That(bodySys.TryGetWoundableTargetByType(
                patient, BodyPartType.Arm, BodyPartSymmetry.Right, out var rightArm), Is.True);

            Assert.That(bodySys.RemoveOrgan(leftArm), Is.True);
            Assert.That(painSys.TryGetPainModifier(
                nerveSys!.Value.Owner, nerveSys.Value.Comp.RootNerve, "PhantomPain",
                out var firstPhantom, nerveSys.Value.Comp), Is.True);
            var firstPain = firstPhantom!.Value.Change;

            Assert.That(bodySys.RemoveOrgan(rightArm), Is.True);
            Assert.That(painSys.TryGetPainModifier(
                nerveSys.Value.Owner, nerveSys.Value.Comp.RootNerve, "PhantomPain",
                out var secondPhantom, nerveSys.Value.Comp), Is.True);
            Assert.That(secondPhantom!.Value.Change, Is.GreaterThan(firstPain),
                "Phantom pain should accumulate instead of being overwritten by the latest severed limb.");
        });
    }

    [Test]
    public async Task PhantomPainStoresRawPainBeforeNerveMultiplier()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;

        await Server.WaitAssertion(() =>
        {
            patient = Server.EntMan.SpawnAtPosition("MobHuman", map.GridCoords);
        });

        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var painSys = entMan.System<ServerPainSystem>();
            var nerveSys = entMan.System<ConsciousnessSystem>().GetNerveSystem(patient);
            Assert.That(nerveSys, Is.Not.Null);
            var nerve = nerveSys!.Value.Comp;

            Assert.That(painSys.TryAddPainMultiplier(
                nerveSys.Value.Owner,
                "ReviewTestMultiplier",
                FixedPoint2.New(2),
                PainType.WoundPain,
                nerve), Is.True);

            Assert.That(bodySys.TryGetWoundableTargetByType(
                patient, BodyPartType.Arm, BodyPartSymmetry.Left, out var leftArm), Is.True);
            Assert.That(bodySys.TryGetWoundableTargetByType(
                patient, BodyPartType.Hand, BodyPartSymmetry.Left, out var leftHand), Is.True);

            // Piercing wounds have a random chance of bone/organ trauma whose pain would be
            // carried into the phantom modifier. Disable passive trauma so the test measures
            // only the raw wound pain instead of depending on the random roll.
            foreach (var part in new[] { leftArm, leftHand })
            {
                var woundable = entMan.GetComponent<WoundableComponent>(part);
                foreach (var trauma in woundable.PassiveTraumaChances.Keys.ToArray())
                    woundable.PassiveTraumaChances[trauma] = FixedPoint2.New(-1);
            }

            var damage = new DamageSpecifier { DamageDict = { ["Piercing"] = FixedPoint2.New(50) } };
            entMan.System<DamageableSystem>().ChangeDamage(patient, damage, targetPart: TargetBodyPart.LeftArm);

            Assert.That(bodySys.TryGetWoundableTargetByType(
                patient, BodyPartType.Arm, BodyPartSymmetry.Left, out _), Is.False);
            Assert.That(painSys.TryGetPainModifier(
                nerveSys.Value.Owner, nerve.RootNerve, "PhantomPain", out var phantom, nerve), Is.True);

            // The carried 35 wound pain must be stored raw, not 35 * 2 and then doubled again
            // when the phantom modifier is evaluated.
            Assert.That(phantom!.Value.Change, Is.LessThan(FixedPoint2.New(60)),
                "Pain multiplier must not be applied twice to phantom pain.");
            Assert.That(phantom.Value.Change, Is.GreaterThanOrEqualTo(FixedPoint2.New(35)));
        });
    }
}
