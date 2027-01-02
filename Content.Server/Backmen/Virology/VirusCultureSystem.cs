using System.Linq;
using Content.Server.Backmen.Disease;
using Content.Shared.Backmen.Virology;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Item;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.Backmen.Virology;

/// <summary>
/// Handles mixing and mutagen-driven mutation of viruses in vials and beakers.
/// Existing chemistry containers are used as culture vessels.
/// </summary>
public sealed partial class VirusCultureSystem : EntitySystem
{
    private static readonly ProtoId<ReagentPrototype> UnstableMutagen = "UnstableMutagen";
    private static readonly FixedPoint2 MutagenDose = FixedPoint2.New(5f);
    private static readonly TimeSpan MutationCooldown = TimeSpan.FromSeconds(20);

    [Dependency] private DiseaseSystem _diseases = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;

    private List<VirusSymptomPrototype>? _symptomPrototypes;
    private bool _updating;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ItemComponent, SolutionChangedEvent>(OnSolutionChanged);
    }

    private void OnSolutionChanged(Entity<ItemComponent> ent, ref SolutionChangedEvent args)
    {
        if (_updating
            || !_diseases.Enabled
            || HasComp<BloodstreamComponent>(ent.Owner))
            return;

        var solution = args.Solution.Comp.Solution;
        var genomes = VirusBloodHelper.CollectGenomes(solution);
        if (genomes.Count == 0)
            return;

        var genome = genomes.Count > 1
            ? MixGenomes(genomes)
            : genomes[0];

        var needRewrite = genomes.Count > 1;
        var hasMutagen = solution.GetTotalPrototypeQuantity(UnstableMutagen) >= MutagenDose;
        var mutatedNow = false;

        if (hasMutagen)
        {
            var culture = EnsureComp<VirusCultureComponent>(ent.Owner);
            if (_timing.CurTime >= culture.NextMutation)
            {
                culture.NextMutation = _timing.CurTime + MutationCooldown;
                if (TryMutate(genome, out var mutated))
                {
                    FixedPoint2 removed;
                    _updating = true;
                    try
                    {
                        removed = _solutions.RemoveReagent(
                            args.Solution,
                            UnstableMutagen,
                            MutagenDose);
                    }
                    finally
                    {
                        _updating = false;
                    }

                    if (removed < MutagenDose)
                        return;

                    genome = mutated;
                    needRewrite = true;
                    mutatedNow = true;
                }
            }
        }

        if (!needRewrite && !mutatedNow)
            return;

        _updating = true;
        try
        {
            if (needRewrite)
            {
                VirusBloodHelper.SetGenomes(solution, new[] { genome });
                _solutions.UpdateChemicals(args.Solution, needsReactionsProcessing: false);
            }

        }
        finally
        {
            _updating = false;
        }
    }

    public VirusGenome MixGenomes(IReadOnlyCollection<VirusGenome> genomes)
    {
        var result = new VirusGenome();
        var first = genomes.First();
        var sameIdentity = genomes.All(genome => genome.LegacyDisease == first.LegacyDisease);

        foreach (var genome in genomes)
        {
            foreach (var gene in genome.Genes)
            {
                var existing = result.Genes.FindIndex(item => item.Symptom == gene.Symptom);
                if (existing < 0)
                {
                    result.Genes.Add(gene);
                }
                else if (result.Genes[existing].Neutered && !gene.Neutered)
                {
                    result.Genes[existing] = gene;
                }
            }
        }

        while (result.Genes.Count > VirusGenome.MaxSymptoms)
            result.Genes.RemoveAt(_random.Next(result.Genes.Count));

        if (sameIdentity
            && result.Genes.Count == first.Genes.Count
            && result.Genes.All(first.Genes.Contains))
        {
            result.LegacyDisease = first.LegacyDisease;
        }

        return result;
    }

    public bool TryMutate(VirusGenome genome, out VirusGenome mutated)
    {
        mutated = genome.Clone();
        var result = mutated;
        // Mutation is intentionally not capped by VirusGenome.MaxSymptoms:
        // mutated strains may accumulate more than two symptoms.
        result.Deduplicate();

        var available = GetSymptomPrototypes()
            .Where(symptom => symptom.CanGenerateRandomly && !symptom.StartsNeutered)
            .ToList();

        var activeSevere = result.Genes.Count(gene =>
            !gene.Neutered
            && _prototype.TryIndex(gene.Symptom, out var symptom)
            && symptom.Severity >= VirusGenome.SevereSymptomThreshold);
        bool ExceedsSevereLimit(VirusSymptomPrototype symptom) =>
            symptom.Severity >= VirusGenome.SevereSymptomThreshold
            && activeSevere >= VirusGenome.MaxMutatedSevereSymptoms;

        var canAdd = result.Genes.Count < VirusGenome.MaxMutatedSymptoms
            && available.Any(symptom =>
                !result.HasSymptom(symptom.ID) && !ExceedsSevereLimit(symptom));
        var canRemove = result.Genes.Count > 1;
        var canNeuter = result.Genes.Any(gene => !gene.Neutered);

        var operations = new List<int>(3);
        if (canAdd)
            operations.Add(0);
        if (canRemove)
            operations.Add(1);
        if (canNeuter)
            operations.Add(2);

        if (operations.Count == 0)
            return false;

        switch (_random.Pick(operations))
        {
            case 0:
                var candidates = available
                    .Where(symptom =>
                        !result.HasSymptom(symptom.ID) && !ExceedsSevereLimit(symptom))
                    .ToList();
                if (candidates.Count == 0)
                    return false;

                var added = _random.Pick(candidates);
                result.Genes.Add(new VirusGene(added.ID));
                break;

            case 1:
                result.Genes.RemoveAt(_random.Next(result.Genes.Count));
                break;

            default:
                var neuterCandidates = result.Genes
                    .Select((gene, index) => (gene, index))
                    .Where(item => !item.gene.Neutered)
                    .ToList();
                if (neuterCandidates.Count == 0)
                    return false;

                var chosenIndex = _random.Pick(neuterCandidates).index;
                var chosen = result.Genes[chosenIndex];
                chosen.Neutered = true;
                result.Genes[chosenIndex] = chosen;
                break;
        }

        result.Deduplicate();
        result.LegacyDisease = null;
        return true;
    }

    private List<VirusSymptomPrototype> GetSymptomPrototypes()
    {
        return _symptomPrototypes ??= _prototype.EnumeratePrototypes<VirusSymptomPrototype>().ToList();
    }
}
