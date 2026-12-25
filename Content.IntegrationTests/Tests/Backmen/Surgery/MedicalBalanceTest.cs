using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Backmen.Surgery.Trauma.Systems;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.CCVar;
using Content.Shared.Backmen.Surgery.Consciousness.Components;
using Content.Shared.Backmen.Surgery.Consciousness.Systems;
using Content.Shared.Backmen.Surgery.Pain;
using Content.Shared.Backmen.Surgery.Pain.Components;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Backmen.Surgery.Traumas.Components;
using Content.Shared.Backmen.Surgery.Wounds;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Backmen.Surgery.Wounds.Systems;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Surgery;

/// <summary>
/// Regression coverage for the first pass of the medical rebalance:
/// raw wound burden drives consciousness, pain shock is no longer cheap, and organ
/// trauma takes several hits instead of deleting an organ with one bullet.
/// </summary>
[TestFixture]
[EnsureCVar(Side.Server, typeof(CCVars), nameof(CCVars.PainEnabled), true)]
public sealed class MedicalBalanceTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    private async Task<(EntityUid Human, EntityUid Arm, EntityUid Wound)> CreateControlledWound(TestMapData map)
    {
        EntityUid human = default;
        EntityUid arm = default;
        EntityUid wound = default;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var woundSys = entMan.System<WoundSystem>();

            human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            Assert.That(bodySys.TryGetWoundableTargetByType(
                human, BodyPartType.Arm, BodyPartSymmetry.Left, out arm), Is.True);
            Assert.That(woundSys.TryInduceWound(arm, "Piercing", FixedPoint2.New(1), out var woundEnt), Is.True);
            wound = woundEnt!.Value.Owner;

            // The wound was created small enough not to roll trauma. Remove the random
            // trauma inflicter so the controlled severity change only exercises WoundShock.
            entMan.RemoveComponent<TraumaInflicterComponent>(wound);
        });

        await Pair.RunTicksSync(2);
        return (human, arm, wound);
    }

    [Test]
    public async Task WoundShock_RawWoundBurdenDrivesCriticalAndDeath()
    {
        var map = await Pair.CreateTestMap();
        var (human, arm, wound) = await CreateControlledWound(map);

        await Server.WaitAssertion(() =>
        {
            Server.EntMan.System<WoundSystem>().SetWoundSeverity(wound, FixedPoint2.New(100));
            Assert.That(Server.EntMan.GetComponent<ConsciousnessComponent>(human).Consciousness,
                Is.EqualTo(FixedPoint2.New(100)),
                "100 Piercing should remove 70 consciousness through pain and 80 through WoundShock.");
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.GetComponent<MobStateComponent>(human).CurrentState,
                Is.EqualTo(MobState.Critical),
                "100 raw Piercing wound burden must cross the Critical threshold without organs or blood loss.");
        });

        await Server.WaitAssertion(() =>
        {
            // A single wound's pain contribution is capped (100 raw severity * 0.7), so
            // 200 raw damage needs two wounds to push total pain to the SoftPainCap.
            var woundSys = Server.EntMan.System<WoundSystem>();
            Assert.That(woundSys.TryInduceWound(arm, "Slash", FixedPoint2.New(1), out var slashWound), Is.True);
            Server.EntMan.RemoveComponent<TraumaInflicterComponent>(slashWound!.Value.Owner);
            woundSys.SetWoundSeverity(slashWound.Value.Owner, FixedPoint2.New(100));
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.GetComponent<MobStateComponent>(human).CurrentState,
                Is.EqualTo(MobState.Dead),
                "200 raw wound burden across two wounds must be lethal without an organ or bleed-out.");
        });
    }

    [Test]
    public async Task TwoStandardPistolHits_DoNotCauseSoftCritical()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;

        await Server.WaitPost(() =>
        {
            human = Server.EntMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var damage = new DamageSpecifier { DamageDict = { ["Piercing"] = FixedPoint2.New(16) } };
            var damageSys = Server.EntMan.System<DamageableSystem>();
            damageSys.ChangeDamage(human, damage, targetPart: TargetBodyPart.LeftArm);
            damageSys.ChangeDamage(human, damage, targetPart: TargetBodyPart.LeftArm);
        });

        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var state = Server.EntMan.GetComponent<MobStateComponent>(human).CurrentState;
            Assert.That(state, Is.Not.EqualTo(MobState.SoftCritical),
                "Two ordinary pistol hits must not drop the player through pain shock.");
            Assert.That(state, Is.EqualTo(MobState.Alive));
        });
    }

    [Test]
    public async Task PainShock_RequiresTheNewBurstThreshold()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;

        await Server.WaitPost(() =>
        {
            human = Server.EntMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var nerveEnt = Server.EntMan.System<ConsciousnessSystem>().GetNerveSystem(human);
            Assert.That(nerveEnt, Is.Not.Null);
            var nerveSys = nerveEnt!.Value;
            var painSys = Server.EntMan.System<Content.Server.Backmen.Surgery.Pain.Systems.ServerPainSystem>();
            Assert.That(painSys.TryAddPainModifier(nerveSys, human, "BalancePain60", FixedPoint2.New(60)),
                Is.True);
        });

        await Pair.RunTicksSync(8);
        await Server.WaitAssertion(() =>
        {
            var nerveEnt = Server.EntMan.System<ConsciousnessSystem>().GetNerveSystem(human);
            Assert.That(nerveEnt, Is.Not.Null);
            var nerveSys = nerveEnt!.Value.Comp;
            Assert.That(nerveSys.ForcePainCrit, Is.False,
                "A 60-point pain spike must no longer trigger the old 52-point pain shock.");
            Assert.That(Server.EntMan.GetComponent<MobStateComponent>(human).CurrentState,
                Is.EqualTo(MobState.Alive));
        });

        await Server.WaitAssertion(() =>
        {
            var nerveEnt = Server.EntMan.System<ConsciousnessSystem>().GetNerveSystem(human);
            Assert.That(nerveEnt, Is.Not.Null);
            var nerveSys = nerveEnt!.Value;
            var painSys = Server.EntMan.System<Content.Server.Backmen.Surgery.Pain.Systems.ServerPainSystem>();
            Assert.That(painSys.TryAddPainModifier(nerveSys, human, "BalancePain25", FixedPoint2.New(25)),
                Is.True);
        });

        await Pair.RunTicksSync(8);
        await Server.WaitAssertion(() =>
        {
            var nerveEnt = Server.EntMan.System<ConsciousnessSystem>().GetNerveSystem(human);
            Assert.That(nerveEnt, Is.Not.Null);
            var nerveSys = nerveEnt!.Value.Comp;
            Assert.That(nerveSys.ForcePainCrit, Is.True,
                "The combined 85-point spike should still trigger pain shock.");
            Assert.That(Server.EntMan.GetComponent<MobStateComponent>(human).CurrentState,
                Is.EqualTo(MobState.SoftCritical));
        });
    }

    [Test]
    public async Task OrganTrauma_16PiercingIsScaledAndDoesNotOneShotAnOrgan()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;
        EntityUid chest = default;
        EntityUid inflicterOwner = default;
        TraumaInflicterComponent? inflicter = null;
        var before = new Dictionary<EntityUid, FixedPoint2>();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            Assert.That(bodySys.TryGetWoundableTargetByType(
                human, BodyPartType.Chest, null, out chest), Is.True);

            foreach (var organ in bodySys.GetBodyOrgans(human))
                before[organ.Id] = organ.Component.OrganIntegrity;

            inflicterOwner = entMan.Spawn();
            inflicter = entMan.EnsureComponent<TraumaInflicterComponent>(inflicterOwner);
            var traumaSys = entMan.System<ServerTraumaSystem>();
            var chestWoundable = entMan.GetComponent<WoundableComponent>(chest);

            Assert.That(
                traumaSys.TryApplyTraumas(
                    (chest, chestWoundable),
                    (inflicterOwner, inflicter),
                    new[] { TraumaType.OrganDamage },
                    FixedPoint2.New(16)),
                Is.True);
        });

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var organs = entMan.System<BkmBodySharedSystem>().GetBodyOrgans(human).ToList();
            var damaged = organs.Where(organ => organ.Component.OrganIntegrity < before[organ.Id]).ToList();

            Assert.That(damaged, Is.Not.Empty, "One organ should have received the scaled trauma.");
            Assert.That(damaged.All(organ => organ.Component.OrganIntegrity == before[organ.Id] - 8),
                Is.True,
                "A 16-point Pierce organ trauma should apply only 8 organ damage (0.5x scaling).");
            Assert.That(organs.Any(organ => organ.Component.OrganSeverity == OrganSeverity.Destroyed),
                Is.False,
                "One 16-point Pierce organ trauma must not destroy a 10+ HP organ.");
        });
    }
}
