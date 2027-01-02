using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Backmen.Disease;
using Content.Server.Backmen.Disease.Components;
using Content.Server.Backmen.Disease.Cures;
using Content.Server.Backmen.Disease.Effects;
using Content.Server.Backmen.Disease.Server;
using Content.Server.Backmen.Virology;
using Content.Server.Hands.Systems;
using Content.Shared.Backmen.Disease;
using Content.Shared.Backmen.Virology;
using Content.Shared.Body.Components;
using Content.Shared.Body.Events;
using Content.Shared.Chat;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Temperature.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.IntegrationTests.Tests.Backmen.Virology;

[TestFixture]
public sealed class VirologyTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    private static VirusGene Gene(string id, bool neutered = false)
    {
        return new VirusGene(new ProtoId<VirusSymptomPrototype>(id), neutered);
    }

    private static VirusGenome Genome(params string[] ids)
    {
        return new VirusGenome(ids.Select(id => Gene(id)));
    }

    [Test]
    public async Task GenomeIdAndProperties_AreDeterministic()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            var first = new VirusGenome(new[] { Gene("ViralFever"), Gene("ViralCough") });
            var second = new VirusGenome(new[] { Gene("ViralCough"), Gene("ViralFever") });

            Assert.That(first.GetGenomeId(), Is.EqualTo(second.GetGenomeId()));

            var properties = first.GetProperties(prototypes);
            var fever = prototypes.Index<VirusSymptomPrototype>("ViralFever");
            var cough = prototypes.Index<VirusSymptomPrototype>("ViralCough");
            Assert.That(properties.Resistance, Is.EqualTo(fever.Resistance + cough.Resistance));
            Assert.That(properties.StageSpeed, Is.EqualTo(fever.StageSpeed + cough.StageSpeed));
            Assert.That(properties.Transmissibility, Is.EqualTo(fever.Transmissibility + cough.Transmissibility));
            Assert.That(properties.Severity, Is.GreaterThan(0f));

            var neutered = new VirusGenome(new[] { Gene("ViralFever", true) });
            Assert.That(neutered.GetProperties(prototypes).Severity, Is.EqualTo(0f));
        });
    }

    [Test]
    public async Task RandomGenome_GeneratesDistinctMildSymptoms()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            var random = Server.ResolveDependency<IRobustRandom>();
            random.SetSeed(1234);

            for (var i = 0; i < 25; i++)
            {
                var genome = VirusGenomeFactory.GenerateRandom(prototypes, random);
                Assert.That(genome.Genes.Count, Is.InRange(1, 2));
                Assert.That(genome.Genes.Count, Is.LessThanOrEqualTo(VirusGenome.MaxSymptoms));
                Assert.That(
                    genome.Genes.Select(gene => gene.Symptom).Distinct().Count(),
                    Is.EqualTo(genome.Genes.Count));
                Assert.That(genome.GetProperties(prototypes).Severity, Is.LessThanOrEqualTo(3f));

                foreach (var gene in genome.Genes)
                {
                    Assert.That(prototypes.TryIndex(gene.Symptom, out var symptom), Is.True);
                    Assert.That(symptom!.Severity, Is.LessThanOrEqualTo(2));
                }
            }
        });
    }

    [Test]
    public async Task Genome_NormalizesToAtMostTwoSymptoms()
    {
        await Server.WaitAssertion(() =>
        {
            var genome = new VirusGenome(new[]
            {
                Gene("ViralFever"),
                Gene("ViralCough"),
                Gene("ViralHeadache"),
            });

            genome.Normalize();
            Assert.That(genome.Genes, Has.Count.EqualTo(VirusGenome.MaxSymptoms));
            Assert.That(
                genome.Genes.Select(gene => gene.Symptom).Distinct().Count(),
                Is.EqualTo(genome.Genes.Count));
        });
    }

    [Test]
    public async Task LegacyDisease_UsesVirusEngine_AndKeepsClassicCures()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            patient = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            entMan.System<DiseaseSystem>().TryAddDisease(patient, "SpaceCold");
        });

        await Pair.RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var carrier = entMan.GetComponent<DiseaseCarrierComponent>(patient);
            Assert.That(carrier.Diseases, Is.Empty);
            Assert.That(carrier.Viruses, Has.Count.EqualTo(1));

            var virus = carrier.Viruses[0];
            Assert.That(virus.Genome.LegacyDisease?.Id, Is.EqualTo("SpaceCold"));
            Assert.That(virus.Genome.Genes.Single().Symptom.Id, Is.EqualTo("LegacySpaceCold"));
            Assert.That(virus.LegacyDiseases, Does.ContainKey("SpaceCold"));
            Assert.That(virus.LegacyDiseases["SpaceCold"].Cures, Is.Not.Empty);

            entMan.System<DiseaseSystem>().CureDisease((patient, carrier), "SpaceCold");
        });

        await Pair.RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var carrier = entMan.GetComponent<DiseaseCarrierComponent>(patient);
            Assert.That(carrier.Viruses, Is.Empty);
            Assert.That(carrier.PastDiseases, Does.Contain(new ProtoId<DiseasePrototype>("SpaceCold")));
        });
    }

    [Test]
    public async Task LegacyWaitCure_StillCuresVirus()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            patient = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            entMan.System<DiseaseSystem>().TryAddDisease(patient, "SpaceCold");
        });

        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var carrier = Server.EntMan.GetComponent<DiseaseCarrierComponent>(patient);
            Assert.That(carrier.Viruses, Has.Count.EqualTo(1));

            var legacy = carrier.Viruses[0].LegacyDiseases["SpaceCold"];
            legacy.Cures.Clear();
            legacy.Cures.Add(new DiseaseJustWaitCure { MaxLength = 2 });
        });

        await Pair.RunTicksSync(SGameTiming.TickRate * 3);
        await Server.WaitAssertion(() =>
        {
            var carrier = Server.EntMan.GetComponent<DiseaseCarrierComponent>(patient);
            Assert.That(carrier.Viruses, Is.Empty);
            Assert.That(carrier.PastDiseases, Does.Contain(new ProtoId<DiseasePrototype>("SpaceCold")));
        });
    }

    [Test]
    public async Task LegacySpaceCold_SpreadsBySneezing()
    {
        var map = await Pair.CreateTestMap();
        EntityUid source = default;
        EntityUid target = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            source = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            target = entMan.SpawnAtPosition(
                "MobHuman",
                map.GridCoords.Offset(new Vector2(0.5f, 0f)));

            entMan.System<DiseaseSystem>().TryAddDisease(source, "SpaceCold");
        });

        await Pair.RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            var spaceCold = prototypes.Index<DiseasePrototype>("SpaceCold");
            Assert.That(
                spaceCold.Effects.OfType<DiseaseSnough>().Any(
                    effect => effect.EmoteId.Id == "Sneeze" && effect.AirTransmit),
                Is.True,
                "Space cold must sneeze and transmit through the air.");

            var sourceCarrier = entMan.GetComponent<DiseaseCarrierComponent>(source);
            var legacy = sourceCarrier.Viruses[0].LegacyDiseases["SpaceCold"];
            legacy.Effects.Clear();
            legacy.Effects.Add(new DiseaseSnough
            {
                Probability = 1f,
                EmoteId = "Sneeze",
                AirTransmit = true,
            });

            var targetCarrier = entMan.GetComponent<DiseaseCarrierComponent>(target);
            targetCarrier.DiseaseResist = -0.7f;
            sourceCarrier.Viruses[0].Stage = 4;
        });

        await Pair.RunTicksSync(SGameTiming.TickRate * 4);

        await Server.WaitAssertion(() =>
        {
            var carrier = Server.EntMan.GetComponent<DiseaseCarrierComponent>(target);
            Assert.That(
                carrier.Viruses.Any(virus => virus.Genome.LegacyDisease?.Id == "SpaceCold"),
                Is.True,
                "A sneeze from a space cold carrier must infect a nearby susceptible mob.");
        });
    }

    [Test]
    public async Task LegacyDamage_IsGatedUntilStageFour()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            patient = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            entMan.System<DiseaseSystem>().TryAddDisease(patient, "VentCough");
        });

        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var carrier = entMan.GetComponent<DiseaseCarrierComponent>(patient);
            var legacy = carrier.Viruses.Single().LegacyDiseases["VentCough"];
            legacy.Effects.OfType<DiseaseHealthChange>().Single().Probability = 1f;
        });

        await Pair.RunTicksSync(SGameTiming.TickRate * 5);
        await Server.WaitAssertion(() =>
        {
            var damage = Server.EntMan.System<DamageableSystem>();
            damage.GetAllDamage(patient).DamageDict.TryGetValue(
                new ProtoId<DamageTypePrototype>("Caustic"), out var caustic);
            Assert.That(caustic, Is.EqualTo(FixedPoint2.Zero),
                "Legacy damage must not fire before the fourth stage.");
        });

        for (var i = 0; i < 5; i++)
        {
            await Server.WaitPost(() =>
            {
                var carrier = Server.EntMan.GetComponent<DiseaseCarrierComponent>(patient);
                if (carrier.Viruses.Count > 0)
                    carrier.Viruses[0].Stage = 4;
            });

            await Pair.RunTicksSync(SGameTiming.TickRate);
        }

        await Server.WaitAssertion(() =>
        {
            var damage = Server.EntMan.System<DamageableSystem>();
            damage.GetAllDamage(patient).DamageDict.TryGetValue(
                new ProtoId<DamageTypePrototype>("Caustic"), out var caustic);
            Assert.That(caustic, Is.GreaterThan(FixedPoint2.Zero),
                "Legacy damage must become active from the fourth stage.");
        });
    }

    [Test]
    public async Task SneezeSpreadsCurrentGenomeAndSyncsBlood()
    {
        var map = await Pair.CreateTestMap();
        EntityUid source = default;
        EntityUid target = default;
        var genome = new VirusGenome(new[]
        {
            Gene("LegacySpaceCold"),
            Gene("ViralCough"),
        });

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            source = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            target = entMan.SpawnAtPosition("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0f)));

            var sourceCarrier = entMan.GetComponent<DiseaseCarrierComponent>(source);
            var targetCarrier = entMan.GetComponent<DiseaseCarrierComponent>(target);
            targetCarrier.DiseaseResist = -0.7f;

            var virusSystem = entMan.System<VirusSystem>();
            Assert.That(virusSystem.TryInfect((source, sourceCarrier), genome, 1f), Is.True);
            sourceCarrier.Viruses[0].Stage = 4;
            virusSystem.SneezeCough(source, sourceCarrier.Viruses[0], "Sneeze");
        });

        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var targetCarrier = entMan.GetComponent<DiseaseCarrierComponent>(target);
            Assert.That(targetCarrier.Viruses, Has.Count.EqualTo(1));

            var received = targetCarrier.Viruses[0].Genome;
            Assert.That(received.Genes.Any(gene => gene.Symptom.Id == "LegacySpaceCold"), Is.True);
            Assert.That(received.Genes.Any(gene => gene.Symptom.Id == "ViralCough"), Is.True);

            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var stream = entMan.GetComponent<BloodstreamComponent>(target);
            Assert.That(solutions.TryGetSolution(target, stream.BloodSolutionName, out _, out var blood), Is.True);
            Assert.That(
                VirusBloodHelper.CollectGenomes(blood!).Any(genomeData => genomeData.GetGenomeId() == received.GetGenomeId()),
                Is.True);
        });
    }

    [Test]
    public async Task InfectedCarrier_HasDiseasedMarkerForHudAndAnalyzer()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            patient = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            var carrier = entMan.GetComponent<DiseaseCarrierComponent>(patient);
            Assert.That(entMan.System<VirusSystem>().TryInfect((patient, carrier), Genome("ViralFever"), 1f), Is.True);
            Assert.That(entMan.HasComponent<DiseasedComponent>(patient), Is.True);

            entMan.System<VirusSystem>().CureVirus((patient, carrier), carrier.Viruses[0]);
        });

        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.HasComponent<DiseasedComponent>(patient), Is.False);
        });
    }

    [Test]
    public async Task Culture_RequiresFullMutagenDose()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var vial = entMan.SpawnAtPosition("ChemistryEmptyVial", map.GridCoords);
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(vial, "drink", out var vialEntity, out var solution), Is.True);

            var genome = Genome("ViralFever");
            Assert.That(solutions.TryAddReagent(
                vialEntity!.Value,
                "Blood",
                FixedPoint2.New(10),
                out _,
                data: new List<ReagentData> { new VirusData(genome) }), Is.True);

            var before = VirusBloodHelper.CollectGenomes(solution!)[0].GetGenomeId();
            Assert.That(solutions.TryAddReagent(
                vialEntity.Value,
                "UnstableMutagen",
                FixedPoint2.New(4.9f),
                out _), Is.True);

            var after = VirusBloodHelper.CollectGenomes(solution!);
            Assert.That(after, Has.Count.EqualTo(1));
            Assert.That(after[0].GetGenomeId(), Is.EqualTo(before));
        });
    }

    [Test]
    public async Task DamagingSymptoms_AreStageGated()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            var bleeding = prototypes.Index<VirusSymptomPrototype>("ViralBleeding");
            Assert.That(bleeding.MinStage, Is.GreaterThanOrEqualTo(4));
            Assert.That(bleeding.SymptomDelay, Is.GreaterThanOrEqualTo(30f));
            Assert.That(bleeding.Effects.OfType<DiseaseHealthChange>(), Is.Empty);

            var hypoxia = prototypes.Index<VirusSymptomPrototype>("ViralHypoxia");
            Assert.That(hypoxia.MinStage, Is.GreaterThanOrEqualTo(4));
            Assert.That(hypoxia.SymptomDelay, Is.GreaterThanOrEqualTo(30f));
        });
    }

    [Test]
    public async Task Symptom_Fires_And_ChangesBodyTemperature()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;
        var genome = Genome("ViralFever");
        var baseline = 0f;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var random = Server.ResolveDependency<IRobustRandom>();
            random.SetSeed(24680);

            patient = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            var carrier = entMan.GetComponent<DiseaseCarrierComponent>(patient);
            Assert.That(entMan.System<VirusSystem>().TryInfect((patient, carrier), genome, 1f), Is.True);
            var temperature = entMan.GetComponent<TemperatureComponent>(patient);
            temperature.AtmosTemperatureTransferEfficiency = 0f;
            baseline = temperature.CurrentTemperature;
        });

        for (var i = 0; i < 90; i++)
        {
            await Server.WaitPost(() =>
            {
                var entMan = Server.EntMan;
                var carrier = entMan.GetComponent<DiseaseCarrierComponent>(patient);
                if (carrier.Viruses.Count == 0)
                    return;

                var virus = carrier.Viruses[0];
                if (virus.SymptomStates.Count > 0)
                    virus.SymptomStates[0].Timer = 0f;
            });

            await Pair.RunTicksSync(SGameTiming.TickRate);
        }

        await Server.WaitAssertion(() =>
        {
            var temperature = Server.EntMan.GetComponent<TemperatureComponent>(patient).CurrentTemperature;
            Assert.That(temperature, Is.GreaterThan(baseline + 0.2f));
        });
    }

    [Test]
    public async Task Infection_SyncsBlood_TransmitsByBlood_AndGrantsImmunity()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;
        EntityUid target = default;
        VirusGenome genome = default!;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            patient = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            target = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            genome = Genome("ViralFever", "ViralCough");

            var carrier = entMan.GetComponent<DiseaseCarrierComponent>(patient);
            var virusSystem = entMan.System<VirusSystem>();
            Assert.That(virusSystem.TryInfect((patient, carrier), genome, 1f), Is.True);
            Assert.That(carrier.Viruses, Has.Count.EqualTo(1));

            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var stream = entMan.GetComponent<BloodstreamComponent>(patient);
            Assert.That(solutions.TryGetSolution(
                patient, stream.BloodSolutionName, out _, out var blood), Is.True);
            Assert.That(VirusBloodHelper.CollectGenomes(blood!)
                .Any(genomeData => genomeData.GetGenomeId() == genome.GetGenomeId()), Is.True);
        });

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var stream = entMan.GetComponent<BloodstreamComponent>(target);
            Assert.That(solutions.TryGetSolution(
                target, stream.BloodSolutionName, out var bloodEntity, out var blood), Is.True);

            blood!.AddReagent(
                new ReagentId("Blood", new List<ReagentData> { new VirusData(genome) }),
                FixedPoint2.New(5));
            solutions.UpdateChemicals(bloodEntity!.Value);

            var targetCarrier = entMan.GetComponent<DiseaseCarrierComponent>(target);
            Assert.That(targetCarrier.Viruses.Any(virus =>
                virus.Genome.GetGenomeId() == genome.GetGenomeId()), Is.True);
        });

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var carrier = entMan.GetComponent<DiseaseCarrierComponent>(patient);
            var virusSystem = entMan.System<VirusSystem>();
            var virus = carrier.Viruses[0];

            virusSystem.CureVirus((patient, carrier), virus);
            Assert.That(carrier.Viruses, Is.Empty);
            Assert.That(carrier.VirusImmunities, Does.Contain(genome.GetGenomeId()));
            Assert.That(virusSystem.TryInfect((patient, carrier), genome, 1f), Is.False);
        });
    }

    [Test]
    public async Task Culture_MixesGenomes_AndMutagenMutatesVial()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var vial = entMan.SpawnAtPosition("ChemistryEmptyVial", map.GridCoords);
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(
                vial, "drink", out var vialEntity, out var solution), Is.True);

            var fever = Genome("ViralFever");
            var cough = Genome("ViralCough");
            Assert.That(solutions.TryAddReagent(
                vialEntity!.Value,
                "Blood",
                FixedPoint2.New(10),
                out _,
                data: new List<ReagentData> { new VirusData(fever) }), Is.True);

            Assert.That(solutions.TryAddReagent(
                vialEntity!.Value,
                "Blood",
                FixedPoint2.New(10),
                out _,
                data: new List<ReagentData> { new VirusData(cough) }), Is.True);

            var mixed = VirusBloodHelper.CollectGenomes(solution!);
            Assert.That(mixed, Has.Count.EqualTo(1));
            Assert.That(mixed[0].Genes.Any(gene => gene.Symptom == "ViralFever"), Is.True);
            Assert.That(mixed[0].Genes.Any(gene => gene.Symptom == "ViralCough"), Is.True);

            var beforeMutation = mixed[0].GetGenomeId();
            Assert.That(solutions.TryAddReagent(
                vialEntity!.Value,
                "UnstableMutagen",
                FixedPoint2.New(5),
                out _), Is.True);

            var mutated = VirusBloodHelper.CollectGenomes(solution!);
            Assert.That(mutated, Has.Count.EqualTo(1));
            Assert.That(mutated[0].GetGenomeId(), Is.Not.EqualTo(beforeMutation));
            Assert.That(solution!.GetTotalPrototypeQuantity("UnstableMutagen"),
                Is.LessThan(FixedPoint2.New(5)));
        });
    }

    [Test]
    public async Task MutatedGenome_CanExceedTwoSymptoms()
    {
        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var culture = entMan.System<VirusCultureSystem>();
            Server.ResolveDependency<IRobustRandom>().SetSeed(13579);

            var template = Genome("ViralFever", "ViralCough");
            var found = false;
            for (var i = 0; i < 64 && !found; i++)
            {
                if (!culture.TryMutate(template.Clone(), out var mutated))
                    continue;

                found = mutated.Genes.Count > VirusGenome.MaxSymptoms;
            }

            Assert.That(found, Is.True,
                "Mutation must be able to produce a strain with more than two symptoms.");
        });
    }

    [Test]
    public async Task Mutation_RespectsGeneAndSevereSymptomCaps()
    {
        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var culture = entMan.System<VirusCultureSystem>();
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            Server.ResolveDependency<IRobustRandom>().SetSeed(24680);

            var templates = new[]
            {
                Genome("ViralChills", "ViralFever", "ViralHeadache", "ViralItching"),
                Genome("ViralVomiting", "ViralHypoxia", "ViralHeadache"),
            };

            foreach (var template in templates)
            {
                for (var i = 0; i < 64; i++)
                {
                    if (!culture.TryMutate(template.Clone(), out var mutated))
                        continue;

                    Assert.That(mutated.Genes.Count,
                        Is.LessThanOrEqualTo(VirusGenome.MaxMutatedSymptoms));

                    var activeSevere = mutated.Genes.Count(gene =>
                        !gene.Neutered
                        && prototypes.Index<VirusSymptomPrototype>(gene.Symptom).Severity
                            >= VirusGenome.SevereSymptomThreshold);
                    Assert.That(activeSevere,
                        Is.LessThanOrEqualTo(VirusGenome.MaxMutatedSevereSymptoms));
                }
            }
        });
    }

    [Test]
    public async Task Diagnoser_PrintsVirusReport_AndRegistersStrain()
    {
        var map = await Pair.CreateTestMap();
        EntityUid machine = default;
        EntityUid serverEntity = default;
        VirusGenome genome = default!;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            machine = entMan.SpawnAtPosition("DiseaseDiagnoser", map.GridCoords);
            serverEntity = entMan.SpawnAtPosition("ChemistryEmptyVial", map.GridCoords);
            entMan.EnsureComponent<DiseaseServerComponent>(serverEntity);
            genome = Genome("ViralSneezing", "ViralCough");

            var machineComponent = entMan.GetComponent<DiseaseMachineComponent>(machine);
            machineComponent.Delay = 0f;
            machineComponent.VirusGenome = genome.Clone();
            entMan.EnsureComponent<DiseaseMachineRunningComponent>(machine);
        });

        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var server = entMan.GetComponent<DiseaseServerComponent>(serverEntity);
            Assert.That(server.VirusGenomes.Any(stored =>
                stored.GetGenomeId() == genome.GetGenomeId()), Is.True);

            var foundReport = false;
            var reportContent = string.Empty;
            var papers = Server.EntMan.EntityQueryEnumerator<PaperComponent>();
            while (papers.MoveNext(out _, out var paper))
            {
                if (paper.Content.Contains("Strain", StringComparison.OrdinalIgnoreCase)
                    || paper.Content.Contains("Штамм", StringComparison.OrdinalIgnoreCase)
                    || paper.Content.Contains("for the doctor", StringComparison.OrdinalIgnoreCase)
                    || paper.Content.Contains("Для врача", StringComparison.OrdinalIgnoreCase))
                {
                    foundReport = true;
                    reportContent = paper.Content;
                    break;
                }
            }

            Assert.That(foundReport, Is.True);
            Assert.That(
                reportContent.Contains("air", StringComparison.OrdinalIgnoreCase)
                || reportContent.Contains("воздух", StringComparison.OrdinalIgnoreCase),
                Is.True);
            Assert.That(
                reportContent.Contains("contact", StringComparison.OrdinalIgnoreCase)
                || reportContent.Contains("контакт", StringComparison.OrdinalIgnoreCase),
                Is.True);
        });
    }

    [Test]
    public async Task VirusVaccine_GrantsGenomeImmunity()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;
        EntityUid healer = default;
        EntityUid vaccine = default;
        VirusGenome genome = default!;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            patient = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            healer = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            vaccine = entMan.SpawnEntity("Vaccine", map.GridCoords);
            genome = Genome("ViralFever");

            var solutions = entMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(vaccine, "drink", out _, out _), Is.True,
                "The vaccinator must output the vaccine in a chemistry vial (test tube).");

            var vaccineComponent = entMan.GetComponent<DiseaseVaccineComponent>(vaccine);
            vaccineComponent.VirusGenome = genome.Clone();
            vaccineComponent.InjectDelay = 0f;

            Assert.That(entMan.System<HandsSystem>().TryPickupAnyHand(
                healer, vaccine, checkActionBlocker: false, animateUser: false, animate: false), Is.True);
        });

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var interact = new AfterInteractEvent(
                healer,
                vaccine,
                patient,
                entMan.GetComponent<TransformComponent>(patient).Coordinates,
                true);
            entMan.EventBus.RaiseLocalEvent(vaccine, interact);
        });

        await Pair.RunTicksSync(20);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var carrier = entMan.GetComponent<DiseaseCarrierComponent>(patient);
            Assert.That(carrier.VirusImmunities, Does.Contain(genome.GetGenomeId()));
        });
    }

    [Test]
    public async Task BloodReplacement_RestoresActiveVirusGenomes()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;
        var genome = Genome("ViralFever");

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            patient = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            var carrier = entMan.GetComponent<DiseaseCarrierComponent>(patient);
            Assert.That(entMan.System<VirusSystem>().TryInfect(
                (patient, carrier), genome, 1f), Is.True);

            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var stream = entMan.GetComponent<BloodstreamComponent>(patient);
            Assert.That(solutions.TryGetSolution(
                patient, stream.BloodSolutionName, out var bloodEntity, out var blood), Is.True);

            blood!.RemoveAllSolution();
            blood.AddReagent("Blood", FixedPoint2.New(600));
            solutions.UpdateChemicals(bloodEntity!.Value);

            Assert.That(carrier.Viruses, Has.Count.EqualTo(1));
            Assert.That(
                VirusBloodHelper.CollectGenomes(blood).Any(stored =>
                    stored.GetGenomeId() == genome.GetGenomeId()),
                Is.True,
                "New blood must be synchronized with the still-active infection.");
        });

        await Pair.RunTicksSync(2);
    }

    [Test]
    public async Task SynchronizeBlood_UpdatesForeignBloodWithVirusData()
    {
        await Server.WaitAssertion(() =>
        {
            var active = Genome("ViralFever");
            var foreign = Genome("ViralCough");
            var solution = new Solution();
            solution.AddReagent(
                new ReagentId("Blood", new List<ReagentData>()),
                FixedPoint2.New(10));
            solution.AddReagent(
                new ReagentId("InsectBlood", new List<ReagentData> { new VirusData(foreign) }),
                FixedPoint2.New(10));
            solution.AddReagent(
                new ReagentId("Water", new List<ReagentData>()),
                FixedPoint2.New(10));

            Assert.That(VirusBloodHelper.SetGenomes(
                solution,
                new[] { active },
                new HashSet<ProtoId<ReagentPrototype>> { new("Blood") }), Is.True);
            Assert.That(VirusBloodHelper.SetGenomes(
                solution,
                new[] { active },
                new HashSet<ProtoId<ReagentPrototype>> { new("Blood") }), Is.False,
                "Blood already carrying the same genomes must not be rebuilt again.");

            var genomes = VirusBloodHelper.CollectGenomes(solution);
            Assert.That(genomes, Has.Count.EqualTo(1));
            Assert.That(genomes[0].GetGenomeId(), Is.EqualTo(active.GetGenomeId()));

            var insect = solution.Contents.Single(quantity =>
                quantity.Reagent.Prototype.Id == "InsectBlood");
            var insectGenomes = (insect.Reagent.Data ?? new List<ReagentData>())
                .OfType<VirusData>()
                .Select(data => data.Genome.GetGenomeId())
                .ToList();
            Assert.That(insectGenomes, Does.Contain(active.GetGenomeId()),
                "Foreign blood that already carried virus data must receive the active genome.");
            Assert.That(insectGenomes, Does.Not.Contain(foreign.GetGenomeId()),
                "The stale genome on foreign blood must be removed.");
             Assert.That(solution.GetTotalPrototypeQuantity("InsectBlood"),
                Is.EqualTo(FixedPoint2.New(10)));

            var water = solution.Contents.Single(quantity =>
                quantity.Reagent.Prototype.Id == "Water");
            Assert.That(
                water.Reagent.Data?.Any(data => data is VirusData) ?? false,
                Is.False,
                "Unmarked foreign reagents must not receive virus data.");
        });
    }

    [Test]
    public async Task SpeechSpread_RequiresActiveAirborneGene()
    {
        var map = await Pair.CreateTestMap();
        EntityUid activeSource = default;
        EntityUid activeTarget = default;
        EntityUid neuteredSource = default;
        EntityUid neuteredTarget = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            activeSource = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            activeTarget = entMan.SpawnAtPosition(
                "MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0f)));

            var farCoords = map.GridCoords.Offset(new Vector2(10f, 0f));
            neuteredSource = entMan.SpawnAtPosition("MobHuman", farCoords);
            neuteredTarget = entMan.SpawnAtPosition(
                "MobHuman", farCoords.Offset(new Vector2(0.5f, 0f)));

            var virusSystem = entMan.System<VirusSystem>();
            var activeGenome = new VirusGenome(new[] { Gene("LegacySpaceCold") })
            {
                LegacyDisease = new ProtoId<DiseasePrototype>("SpaceCold"),
            };
            var neuteredGenome = new VirusGenome(new[] { Gene("LegacySpaceCold", true) })
            {
                LegacyDisease = new ProtoId<DiseasePrototype>("SpaceCold"),
            };

            var activeCarrier = entMan.GetComponent<DiseaseCarrierComponent>(activeSource);
            var neuteredCarrier = entMan.GetComponent<DiseaseCarrierComponent>(neuteredSource);
            entMan.GetComponent<DiseaseCarrierComponent>(activeTarget).DiseaseResist = -0.7f;
            entMan.GetComponent<DiseaseCarrierComponent>(neuteredTarget).DiseaseResist = -0.7f;

            Assert.That(virusSystem.TryInfect((activeSource, activeCarrier), activeGenome, 1f), Is.True);
            Assert.That(virusSystem.TryInfect((neuteredSource, neuteredCarrier), neuteredGenome, 1f), Is.True);
            activeCarrier.Viruses[0].Stage = 4;

            entMan.EventBus.RaiseLocalEvent(
                activeSource,
                new EntitySpokeEvent(activeSource, "test", "test"));
            entMan.EventBus.RaiseLocalEvent(
                neuteredSource,
                new EntitySpokeEvent(neuteredSource, "test", "test"));
        });

        await Pair.RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            Assert.That(
                entMan.GetComponent<DiseaseCarrierComponent>(activeTarget).Viruses,
                Has.Count.EqualTo(1),
                "An active LegacySpaceCold must still spread when its carrier speaks.");
            Assert.That(
                entMan.GetComponent<DiseaseCarrierComponent>(neuteredTarget).Viruses,
                Is.Empty,
                "A neutered airborne symptom must not spread through speech.");
        });
    }

    [Test]
    public async Task SetGenomes_MergesMatchingBloodDuplicatesInBothOrders()
    {
        await Server.WaitAssertion(() =>
        {
            var target = Genome("ViralFever", "ViralCough");
            var partial = Genome("ViralFever");
            var bloodReagents = new HashSet<ProtoId<ReagentPrototype>>
            {
                new("Blood"),
            };

            foreach (var matchingFirst in new[] { false, true })
            {
                var solution = new Solution();
                var firstData = matchingFirst
                    ? new List<ReagentData> { new VirusData(target) }
                    : new List<ReagentData> { new VirusData(partial) };
                var secondData = matchingFirst
                    ? new List<ReagentData> { new VirusData(partial) }
                    : new List<ReagentData> { new VirusData(target) };

                solution.Contents.Add(new ReagentQuantity(
                    new ReagentId("Blood", firstData), FixedPoint2.New(10)));
                solution.Contents.Add(new ReagentQuantity(
                    new ReagentId("Blood", secondData), FixedPoint2.New(10)));
                solution.Volume = FixedPoint2.New(20);

                Assert.That(VirusBloodHelper.SetGenomes(
                    solution, new[] { target }, bloodReagents), Is.True);

                var entries = solution.Contents
                    .Where(quantity => quantity.Reagent.Prototype.Id == "Blood")
                    .ToList();
                Assert.That(entries, Has.Count.EqualTo(1),
                    $"Duplicate matching blood entries must merge (matchingFirst={matchingFirst}).");
                Assert.That(entries[0].Quantity, Is.EqualTo(FixedPoint2.New(20)));
                Assert.That(VirusBloodHelper.CollectGenomes(solution).Single().GetGenomeId(),
                    Is.EqualTo(target.GetGenomeId()));
            }
        });
    }

    [Test]
    public async Task VirusData_DoesNotMakeOwnBloodForeign()
    {
        var map = await Pair.CreateTestMap();
        EntityUid legacyPatient = default;
        EntityUid dynamicPatient = default;
        EntityUid control = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            legacyPatient = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            dynamicPatient = entMan.SpawnAtPosition(
                "MobHuman",
                map.GridCoords.Offset(new Vector2(0.5f, 0f)));
            control = entMan.SpawnAtPosition(
                "MobHuman",
                map.GridCoords.Offset(new Vector2(1f, 0f)));

            var disease = entMan.System<DiseaseSystem>();
            disease.TryAddDisease(legacyPatient, "SpaceCold");

            var dynamicCarrier = entMan.GetComponent<DiseaseCarrierComponent>(dynamicPatient);
            Assert.That(
                entMan.System<VirusSystem>().TryInfect(
                    (dynamicPatient, dynamicCarrier), Genome("ViralCough"), 1f),
                Is.True);

            var solutions = entMan.System<SharedSolutionContainerSystem>();
            foreach (var patient in new[] { legacyPatient, dynamicPatient })
            {
                var stream = entMan.GetComponent<BloodstreamComponent>(patient);
                Assert.That(
                    solutions.TryGetSolution(patient, stream.BloodSolutionName, out _, out var blood),
                    Is.True);
                Assert.That(VirusBloodHelper.HasVirus(blood!), Is.True);

                var reference = stream.BloodReferenceSolution.Contents
                    .First(quantity => quantity.Reagent.Prototype.Id == "Blood")
                    .Reagent;
                var ownBlood = blood!.Contents
                    .First(quantity => quantity.Reagent.Prototype.Id == "Blood")
                    .Reagent;

                Assert.That(ownBlood.Equals(reference), Is.False,
                    "VirusData must be the only difference from the reference blood id.");

                var exclusion = new MetabolismExclusionEvent();
                exclusion.Reagents.Add(reference);
                Assert.That(exclusion.IsExcluded(ownBlood), Is.True,
                    "Own blood must stay excluded from metabolism while it carries a virus.");
            }
        });

        await Pair.RunTicksSync(SGameTiming.TickRate * 15);

        await Server.WaitAssertion(() =>
        {
            var damage = Server.EntMan.System<DamageableSystem>();
            foreach (var patient in new[] { legacyPatient, dynamicPatient, control })
            {
                damage.GetAllDamage(patient).DamageDict.TryGetValue(
                    new ProtoId<DamageTypePrototype>("Poison"), out var poison);
                Assert.That(poison, Is.EqualTo(FixedPoint2.Zero),
                    $"An infected host must not metabolize its own blood as poison (uid={patient}).");
            }
        });
    }

    [Test]
    public async Task EnvironmentalIndexCases_AreRateLimited()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var disease = entMan.System<DiseaseSystem>();
            var first = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            var second = entMan.SpawnAtPosition(
                "MobHuman",
                map.GridCoords.Offset(new Vector2(0.5f, 0f)));

            Assert.That(disease.TryInfectFromEnvironment(first, "SpaceCold"), Is.True);
            Assert.That(disease.TryInfectFromEnvironment(second, "SpaceCold"), Is.False,
                "Environmental index cases must respect the natural outbreak cooldown.");
        });

        await Pair.RunTicksSync(2);
    }

    [Test]
    public async Task ForeignBlood_IsStillMetabolizedAsPoison()
    {
        var map = await Pair.CreateTestMap();
        EntityUid donor = default;
        EntityUid recipient = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            donor = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            recipient = entMan.SpawnAtPosition(
                "MobHuman",
                map.GridCoords.Offset(new Vector2(0.5f, 0f)));

            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var donorStream = entMan.GetComponent<BloodstreamComponent>(donor);
            var recipientStream = entMan.GetComponent<BloodstreamComponent>(recipient);

            var donorReference = donorStream.BloodReferenceSolution.Contents
                .First(quantity => quantity.Reagent.Prototype.Id == "Blood")
                .Reagent;
            var recipientReference = recipientStream.BloodReferenceSolution.Contents
                .First(quantity => quantity.Reagent.Prototype.Id == "Blood")
                .Reagent;

            Assert.That(donorReference.Equals(recipientReference), Is.False,
                "Different hosts must have different blood identity (DNA).");

            var exclusion = new MetabolismExclusionEvent();
            exclusion.Reagents.Add(recipientReference);
            Assert.That(exclusion.IsExcluded(donorReference), Is.False,
                "Foreign blood must remain eligible for metabolism.");

            Assert.That(
                solutions.TryGetSolution(
                    recipient,
                    recipientStream.BloodSolutionName,
                    out var bloodEntity,
                    out var blood),
                Is.True);
            blood!.AddReagent(donorReference, FixedPoint2.New(10));
            solutions.UpdateChemicals(bloodEntity!.Value);
        });

        await Pair.RunTicksSync(SGameTiming.TickRate * 3);

        await Server.WaitAssertion(() =>
        {
            var damage = Server.EntMan.System<DamageableSystem>();
            damage.GetAllDamage(recipient).DamageDict.TryGetValue(
                new ProtoId<DamageTypePrototype>("Poison"), out var poison);
            Assert.That(poison, Is.GreaterThan(FixedPoint2.Zero),
                "Foreign blood must still poison the recipient when metabolized.");
        });
    }

    [Test]
    public async Task ViralHypoxia_OnlyDamagesFromStageFour()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;
        EntityUid control = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var random = Server.ResolveDependency<IRobustRandom>();
            random.SetSeed(13579);

            patient = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            control = entMan.SpawnAtPosition(
                "MobHuman",
                map.GridCoords.Offset(new Vector2(0.5f, 0f)));

            var carrier = entMan.GetComponent<DiseaseCarrierComponent>(patient);
            Assert.That(
                entMan.System<VirusSystem>().TryInfect(
                    (patient, carrier), Genome("ViralHypoxia"), 1f),
                Is.True);
        });

        for (var i = 0; i < 10; i++)
        {
            await Server.WaitPost(() => ForceSymptomTimer(patient, 1));
            await Pair.RunTicksSync(SGameTiming.TickRate);
        }

        await Server.WaitAssertion(() =>
        {
            var damage = Server.EntMan.System<DamageableSystem>();
            damage.GetAllDamage(patient).DamageDict.TryGetValue(
                new ProtoId<DamageTypePrototype>("Asphyxiation"), out var patientAsphyxiation);
            damage.GetAllDamage(control).DamageDict.TryGetValue(
                new ProtoId<DamageTypePrototype>("Asphyxiation"), out var controlAsphyxiation);
            Assert.That(patientAsphyxiation,
                Is.LessThanOrEqualTo(controlAsphyxiation + FixedPoint2.New(0.25f)),
                "A stage-gated symptom must not damage the host during the early stages.");
        });

        for (var i = 0; i < 20; i++)
        {
            await Server.WaitPost(() => ForceSymptomTimer(patient, 4));
            await Pair.RunTicksSync(SGameTiming.TickRate);
        }

        await Server.WaitAssertion(() =>
        {
            var damage = Server.EntMan.System<DamageableSystem>();
            damage.GetAllDamage(patient).DamageDict.TryGetValue(
                new ProtoId<DamageTypePrototype>("Asphyxiation"), out var patientAsphyxiation);
            damage.GetAllDamage(control).DamageDict.TryGetValue(
                new ProtoId<DamageTypePrototype>("Asphyxiation"), out var controlAsphyxiation);
            Assert.That(patientAsphyxiation,
                Is.GreaterThan(controlAsphyxiation + FixedPoint2.New(0.25f)),
                "The hypoxia symptom must cause damage after the virus reaches stage four.");
        });
    }

    private void ForceSymptomTimer(EntityUid patient, int stage)
    {
        var entMan = Server.EntMan;
        var carrier = entMan.GetComponent<DiseaseCarrierComponent>(patient);
        if (carrier.Viruses.Count == 0)
            return;

        var virus = carrier.Viruses[0];
        virus.Stage = stage;
        if (virus.SymptomStates.Count > 0)
            virus.SymptomStates[0].Timer = 0f;
    }
}
