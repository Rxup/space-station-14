using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Backmen.Disease;
using Content.Server.Backmen.Hygiene;
using Content.Server.CombatMode;
using Content.Server.Weapons.Melee;
using Content.Shared.Backmen.Disease;
using Content.Shared.Backmen.Hygiene;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using BackmenCCVars = Content.Shared.Backmen.CCVar.CCVars;

namespace Content.IntegrationTests.Tests.Backmen.Hygiene;

[TestFixture]
public sealed class ContaminationDiseaseTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";
    private static readonly EntProtoId Paper = "Paper";
    private static readonly ProtoId<DiseasePrototype> SpaceCold = "SpaceCold";
    private static readonly ProtoId<ReagentPrototype> Blood = "Blood";
    private static readonly ProtoId<ReagentPrototype> Vomit = "Vomit";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    [EnsureCVar(Side.Server, typeof(BackmenCCVars), nameof(BackmenCCVars.GameDiseaseEnabled), true)]
    public async Task ContaminatedBloodCarriesDiseaseByContactAndWashingClearsIt()
    {
        var testMap = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var stains = entMan.System<StainSystem>();
            var diseases = entMan.System<DiseaseSystem>();
            var interaction = entMan.System<SharedInteractionSystem>();

            var source = entMan.SpawnAtPosition(MobHuman, testMap.GridCoords);
            diseases.TryAddDisease(source, SpaceCold);
            Assert.That(IsInfected(entMan.GetComponent<DiseaseCarrierComponent>(source), SpaceCold),
                Is.True,
                "The test needs an infected blood source.");

            var paper = entMan.SpawnAtPosition(Paper, testMap.GridCoords);
            Assert.That(stains.Stain(paper, new Solution(Blood, 10f), FixedPoint2.New(5f), pathogenSource: source),
                Is.True,
                "Infected blood should stain the paper.");
            Assert.That(stains.HasPathogen(paper, SpaceCold), Is.True,
                "Stains left by infected blood should carry the source's disease.");

            stains.Wash(paper, 0.5f);
            Assert.That(stains.HasPathogen(paper, SpaceCold), Is.True,
                "Partial washing must leave contamination while the stain remains.");

            var target = entMan.SpawnAtPosition(MobHuman, testMap.GridCoords);
            var targetCarrier = entMan.GetComponent<DiseaseCarrierComponent>(target);
            MakeSusceptible(targetCarrier);
            interaction.DoContactInteraction(target, paper);
            Assert.That(IsInfected(targetCarrier, SpaceCold), Is.True,
                "Touching a contaminated item should infect a susceptible mob.");

            stains.Wash(paper, 1f);
            Assert.That(stains.HasPathogen(paper, SpaceCold), Is.False,
                "Washing the item should remove the pathogens.");

            var afterWash = entMan.SpawnAtPosition(MobHuman, testMap.GridCoords);
            var afterWashCarrier = entMan.GetComponent<DiseaseCarrierComponent>(afterWash);
            MakeSusceptible(afterWashCarrier);
            interaction.DoContactInteraction(afterWash, paper);
            Assert.That(afterWashCarrier.Diseases, Is.Empty,
                "A washed item should no longer infect anyone.");
            Assert.That(afterWashCarrier.Viruses, Is.Empty,
                "A washed item should no longer infect anyone.");
        });
    }

    [Test]
    [EnsureCVar(Side.Server, typeof(BackmenCCVars), nameof(BackmenCCVars.GameDiseaseEnabled), true)]
    public async Task InjuryAndVomitLeaveInfectiousStainsFromTheSource()
    {
        var testMap = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var stains = entMan.System<StainSystem>();
            var diseases = entMan.System<DiseaseSystem>();

            var source = entMan.SpawnAtPosition(MobHuman, testMap.GridCoords);
            diseases.TryAddDisease(source, SpaceCold);

            var attacker = entMan.SpawnAtPosition(MobHuman, testMap.GridCoords.Offset(Vector2.UnitX * 0.5f));
            entMan.System<CombatModeSystem>().SetInCombatMode(attacker, true);
            var melee = entMan.System<MeleeWeaponSystem>();
            Assert.That(melee.TryGetWeapon(attacker, out var weaponUid, out var weapon), Is.True);
            Assert.That(melee.AttemptLightAttack(attacker, weaponUid, weapon!, source), Is.True);
            Assert.That(stains.HasPathogen(attacker, SpaceCold), Is.True,
                "The victim's infected blood should contaminate the attacker's hands.");

            var vomit = new VomitedEvent(source, new Solution(Vomit, 10f));
            entMan.EventBus.RaiseLocalEvent(source, ref vomit, true);
            Assert.That(stains.HasPathogen(source, SpaceCold), Is.True,
                "Vomit from an infected mob should contaminate them with their disease.");
        });
    }

    [Test]
    [EnsureCVar(Side.Server, typeof(BackmenCCVars), nameof(BackmenCCVars.GameDiseaseEnabled), false)]
    public async Task DisabledDiseaseSystemKeepsContaminationInert()
    {
        var testMap = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var stains = entMan.System<StainSystem>();
            var diseases = entMan.System<DiseaseSystem>();
            var interaction = entMan.System<SharedInteractionSystem>();
            var prototypes = Server.ResolveDependency<IPrototypeManager>();

            Assert.That(diseases.Enabled, Is.False);

            var source = entMan.SpawnAtPosition(MobHuman, testMap.GridCoords);
            diseases.TryAddDisease(source, SpaceCold);
            var sourceCarrier = entMan.GetComponent<DiseaseCarrierComponent>(source);
            Assert.That(sourceCarrier.Diseases, Is.Empty,
                "A disabled disease system must reject TryAddDisease.");

            // Simulate a carrier infected before the subsystem was switched off.
            sourceCarrier.Diseases.Add(prototypes.Index<DiseasePrototype>(SpaceCold));

            var paper = entMan.SpawnAtPosition(Paper, testMap.GridCoords);
            Assert.That(stains.Stain(paper, new Solution(Blood, 10f), FixedPoint2.New(5f), pathogenSource: source),
                Is.True);
            Assert.That(stains.HasPathogens(paper), Is.False,
                "Contamination must not collect pathogens while the disease subsystem is disabled.");

            var target = entMan.SpawnAtPosition(MobHuman, testMap.GridCoords);
            var targetCarrier = entMan.GetComponent<DiseaseCarrierComponent>(target);
            MakeSusceptible(targetCarrier);
            interaction.DoContactInteraction(target, paper);
            diseases.TryInfect((target, targetCarrier), SpaceCold, 1f, forced: true);
            Assert.That(targetCarrier.Diseases, Is.Empty,
                "A disabled disease system must not infect through contamination or direct calls.");
        });
    }

    /// <summary>
    /// Makes the next contact infection attempt with <see cref="StainSystem.ContactPathogenInfectionChance"/>
    /// guaranteed to pass, so the test does not depend on random rolls.
    /// </summary>
    private static void MakeSusceptible(DiseaseCarrierComponent carrier)
    {
        carrier.DiseaseResist = -(1f - StainSystem.ContactPathogenInfectionChance);
    }

    private static bool IsInfected(DiseaseCarrierComponent carrier, ProtoId<DiseasePrototype> disease)
    {
        return carrier.Diseases.Any(existing => existing.ID == disease)
            || carrier.Viruses.Any(existing => existing.Genome.LegacyDisease == disease);
    }
}
