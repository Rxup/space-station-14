using Content.IntegrationTests.Fixtures;
using Content.Server.Backmen.Surgery.Consciousness.Systems;
using Content.Server.Medical;
using Content.Shared.Alert;
using Content.Shared.Backmen.Surgery.Consciousness;
using Content.Shared.FixedPoint;
using Content.Shared.MedicalScanner;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

/// <summary>
/// Regression coverage for the health analyzer readability pass: pain bands match the
/// current reflex thresholds, SoftCritical has its own alert, and blood loss is not
/// presented as Airloss damage.
/// </summary>
[TestFixture]
public sealed class HealthAnalyzerReadabilityTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task PainScale_UsesCurrentReflexThresholds()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(HealthAnalyzerPainScale.GetStage(0f), Is.EqualTo(HealthAnalyzerPainStage.None));
                Assert.That(HealthAnalyzerPainScale.GetStage(2.49f), Is.EqualTo(HealthAnalyzerPainStage.None));
                Assert.That(HealthAnalyzerPainScale.GetStage(2.5f), Is.EqualTo(HealthAnalyzerPainStage.Pain));
                Assert.That(HealthAnalyzerPainScale.GetStage(34.99f), Is.EqualTo(HealthAnalyzerPainStage.Pain));
                Assert.That(HealthAnalyzerPainScale.GetStage(35f), Is.EqualTo(HealthAnalyzerPainStage.Agony));
                Assert.That(HealthAnalyzerPainScale.GetStage(79.99f), Is.EqualTo(HealthAnalyzerPainStage.Agony));
                Assert.That(HealthAnalyzerPainScale.GetStage(80f), Is.EqualTo(HealthAnalyzerPainStage.PainShock));
                Assert.That(HealthAnalyzerPainScale.GetStage(105f), Is.EqualTo(HealthAnalyzerPainStage.PainShock),
                    "SoftPainCap must be reported as pain shock, not as the old Moderate band.");
                Assert.That(HealthAnalyzerPainScale.GetStage(119.99f), Is.EqualTo(HealthAnalyzerPainStage.PainShock));
                Assert.That(HealthAnalyzerPainScale.GetStage(120f), Is.EqualTo(HealthAnalyzerPainStage.Extreme));
                Assert.That(HealthAnalyzerPainScale.GetStage(250f), Is.EqualTo(HealthAnalyzerPainStage.Extreme),
                    "PainCap must stay at the extreme band instead of introducing a Fatal band at 250.");
            });
        });
    }

    [Test]
    public async Task SoftCritical_UsesDedicatedPainShockAlert()
    {
        await Server.WaitAssertion(() =>
        {
            var proto = Server.ProtoMan.Index<EntityPrototype>("MobHuman");
            var thresholds = (MobThresholdsComponent) proto.Components["MobThresholds"].Component;

            Assert.That(thresholds.StateAlertDict[MobState.SoftCritical].Id, Is.EqualTo("HumanPainShock"),
                "SoftCritical must not reuse the unconscious HumanCrit alert.");
            Assert.That(thresholds.StateAlertDict[MobState.SoftCritical],
                Is.Not.EqualTo(thresholds.StateAlertDict[MobState.Critical]));
            Assert.That(Server.ProtoMan.TryIndex(thresholds.StateAlertDict[MobState.SoftCritical],
                out AlertPrototype? alert), Is.True);
            Assert.That(alert!.Category?.Id, Is.EqualTo("Health"));
        });
    }

    [Test]
    public async Task HealthAnalyzer_SeparatesBloodlossFromAirloss()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;

        await Server.WaitAssertion(() =>
        {
            human = Server.EntMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var consciousnessSys = Server.EntMan.System<ServerConsciousnessSystem>();

            Assert.That(consciousnessSys.AddConsciousnessModifier(human, human, FixedPoint2.New(-30),
                "Bloodloss", ConsciousnessModType.Pain), Is.True);
            Assert.That(consciousnessSys.AddConsciousnessModifier(human, human, FixedPoint2.New(-20),
                ConsciousnessModifierIds.Asphyxiation, ConsciousnessModType.Pain), Is.True);
        });

        await Server.WaitAssertion(() =>
        {
            var state = Server.EntMan.System<HealthAnalyzerSystem>().GetHealthAnalyzerUiState(human);
            var damage = state.Damage;

            Assert.That(state.PainCauses, Is.Not.Null);
            Assert.That(state.PainCauses!["Bloodloss"], Is.EqualTo(30f).Within(0.01f));
            Assert.That(state.PainCauses![ConsciousnessModifierIds.Asphyxiation], Is.EqualTo(20f).Within(0.01f));

            Assert.That(damage, Is.Not.Null);
            Assert.That(damage!.Total, Is.EqualTo(20f).Within(0.01f),
                "Blood loss consciousness points must not be counted as Airloss damage.");
            Assert.That(damage.Groups["Airloss"], Is.EqualTo(20f).Within(0.01f));
            Assert.That(damage.Types.ContainsKey("Bloodloss"), Is.False);
            Assert.That(damage.Types[ConsciousnessModifierIds.Asphyxiation], Is.EqualTo(20f).Within(0.01f));
            Assert.That(damage.BloodlossConsciousness, Is.EqualTo(30f).Within(0.01f));
        });
    }
}
