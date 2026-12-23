using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Medical;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery.Consciousness.Components;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Backmen.Surgery.Wounds.Systems;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

/// <summary>
/// Verifies the spawnable McUrist human gets random limb and organ damage while
/// staying below the human death threshold.
/// </summary>
[TestFixture]
public sealed class McUristTest : GameTest
{
    private static readonly EntProtoId McUrist = "McUrist";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task McUrist_IsSpawnableHumanWithRandomInjuriesUnderTwoHundred()
    {
        await Server.WaitAssertion(() =>
        {
            var proto = Server.ProtoMan.Index<EntityPrototype>(McUrist);
            Assert.That(proto.Abstract, Is.False);
            Assert.That(proto.HideSpawnMenu, Is.False, "McUrist must be available to spawn from the spawn menu.");
        });

        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var wounds = entMan.System<WoundSystem>();
            var healthAnalyzer = entMan.System<HealthAnalyzerSystem>();

            var totals = new List<float>();
            var sawLimbWound = false;
            var sawOrganDamage = false;

            for (var i = 0; i < 20; i++)
            {
                var human = entMan.SpawnAtPosition(McUrist, map.GridCoords);

                Assert.That(entMan.HasComponent<BodyComponent>(human), Is.True, "McUrist must be a whole human.");

                var state = healthAnalyzer.GetHealthAnalyzerUiState(human);
                Assert.That(state.Damage, Is.Not.Null, "McUrist must have analyzer-readable damage.");
                var total = state.Damage!.Total;
                var mobState = entMan.GetComponent<MobStateComponent>(human).CurrentState;
                var consciousness = entMan.GetComponent<ConsciousnessComponent>(human);
                Assert.That(mobState, Is.Not.EqualTo(MobState.Dead),
                    $"McUrist must not spawn dead (total={total:F1}, pain={state.TotalPain:F1}, " +
                    $"consciousness={consciousness.Consciousness:F1}/{consciousness.Threshold:F1}/{consciousness.Cap:F1}).");
                Assert.That(total, Is.LessThan(200f), "McUrist total damage must stay below 200.");
                Assert.That(total, Is.GreaterThan(0f), "McUrist must spawn injured.");
                totals.Add(total);

                if (!bodySys.TryGetWoundableTargetByType(human, BodyPartType.Chest, null, out var chest))
                    continue;

                if (bodySys.GetOrgansForWoundable(chest)
                    .Any(organ => organ.Component.OrganIntegrity < organ.Component.IntegrityCap))
                    sawOrganDamage = true;

                foreach (var target in bodySys.GetWoundableTargets(human))
                {
                    if (!entMan.TryGetComponent<OrganComponent>(target, out var organ)
                        || organ.Category is not { } category
                        || !SurgeryBodyPartMapping.TryGetBodyPartType(category, out var partType, out _)
                        || partType is not (BodyPartType.Arm or BodyPartType.Hand or BodyPartType.Leg or BodyPartType.Foot))
                        continue;

                    if (wounds.GetWoundableWounds(target).Any(wound => !wound.Comp.IsScar))
                    {
                        sawLimbWound = true;
                        break;
                    }
                }
            }

            Assert.That(totals.Count, Is.EqualTo(20));
            Assert.That(totals.Distinct().Count(), Is.GreaterThan(1), "McUrist injuries must be random.");
            Assert.That(sawLimbWound, Is.True, "McUrist must receive random limb wounds.");
            Assert.That(sawOrganDamage, Is.True, "McUrist must receive random organ damage.");
        });
    }
}
