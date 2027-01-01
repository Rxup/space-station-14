using System.Linq;
using Content.Shared.Backmen.Virology;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Backmen.Virology;

/// <summary>
/// Creates random strains for outbreak events and admin tools.
/// </summary>
public static class VirusGenomeFactory
{
    public static VirusGenome GenerateRandom(
        IPrototypeManager prototypes,
        IRobustRandom random,
        int minSymptoms = 2,
        int maxSymptoms = 2,
        float maxSeverity = 3f,
        int maxSymptomSeverity = 2)
    {
        minSymptoms = Math.Clamp(minSymptoms, 1, VirusGenome.MaxSymptoms);
        maxSymptoms = Math.Clamp(maxSymptoms, minSymptoms, VirusGenome.MaxSymptoms);

        var candidates = prototypes.EnumeratePrototypes<VirusSymptomPrototype>()
            .Where(symptom => symptom.CanGenerateRandomly
                && !symptom.StartsNeutered
                && symptom.Severity <= maxSymptomSeverity)
            .ToList();

        if (candidates.Count == 0)
            return new VirusGenome();

        random.Shuffle(candidates);
        var target = random.Next(minSymptoms, maxSymptoms + 1);
        var result = new VirusGenome();

        foreach (var candidate in candidates)
        {
            if (result.Genes.Count >= target)
                break;

            if (result.HasSymptom(candidate.ID))
                continue;

            result.Genes.Add(new VirusGene(candidate.ID, candidate.StartsNeutered));
            if (result.Genes.Count >= minSymptoms
                && VirusGenomeEvaluator.Compute(result, prototypes).Severity > maxSeverity)
            {
                result.Genes.RemoveAt(result.Genes.Count - 1);
            }
        }

        if (result.Genes.Count == 0)
        {
            var fallback = candidates[random.Next(candidates.Count)];
            result.Genes.Add(new VirusGene(fallback.ID, fallback.StartsNeutered));
        }

        return result;
    }
}
