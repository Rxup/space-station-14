using System.Linq;
using Content.Shared.Backmen.Virology;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Server.Backmen.Virology;

/// <summary>
/// Utility methods for storing dynamic viruses in blood reagent data.
/// </summary>
public static class VirusBloodHelper
{
    private static readonly HashSet<ProtoId<ReagentPrototype>> BloodReagents = new()
    {
        "Blood", "InsectBlood", "CopperBlood", "AmmoniaBlood",
        "SulfurBlood", "ZombieBlood", "SyntheticBlood", "InactiveBlood",
    };

    public static bool IsBloodReagent(ProtoId<ReagentPrototype> prototype)
    {
        return BloodReagents.Contains(prototype);
    }

    public static List<VirusGenome> CollectGenomes(Solution solution)
    {
        var result = new List<VirusGenome>();
        var seen = new HashSet<string>();

        foreach (var quantity in solution.Contents)
        {
            if (quantity.Reagent.Data is not { } data)
                continue;

            foreach (var dataEntry in data)
            {
                if (dataEntry is not VirusData virus)
                    continue;

                var genome = virus.Genome.Clone();
                var id = genome.GetGenomeId();
                if (id == "EMPTY" || !seen.Add(id))
                    continue;

                result.Add(genome);
            }
        }

        return result;
    }

    public static bool HasVirus(Solution solution)
    {
        return CollectGenomes(solution).Count > 0;
    }

    /// <summary>
    /// Replaces the virus data on every blood reagent entry with the supplied
    /// genomes while preserving the blood's DNA and other reagent data.
    /// </summary>
    public static bool SetGenomes(
        Solution solution,
        IReadOnlyCollection<VirusGenome> genomes,
        IReadOnlyCollection<ProtoId<ReagentPrototype>>? bloodReagents = null)
    {
        var changed = false;
        var rebuilt = new List<ReagentQuantity>(solution.Contents.Count);
        var targetIds = genomes.Select(genome => genome.GetGenomeId()).ToList();

        foreach (var quantity in solution.Contents)
        {
            // Also update foreign blood reagents that already carry virus data:
            // otherwise a stale genome on such a reagent can re-infect the
            // patient after the strain has been replaced or cured.
            var isBlood = HasVirusData(quantity.Reagent)
                || (bloodReagents != null
                    ? bloodReagents.Contains(quantity.Reagent.Prototype)
                    : IsBloodReagent(quantity.Reagent.Prototype));

            if (!isBlood)
            {
                rebuilt.Add(quantity);
                continue;
            }

            if (HasMatchingVirusData(quantity.Reagent, targetIds))
            {
                var mergedIntoRebuilt = false;
                for (var i = 0; i < rebuilt.Count; i++)
                {
                    if (rebuilt[i].Reagent != quantity.Reagent)
                        continue;

                    rebuilt[i] = new ReagentQuantity(
                        quantity.Reagent,
                        rebuilt[i].Quantity + quantity.Quantity);
                    changed = true;
                    mergedIntoRebuilt = true;
                    break;
                }

                if (!mergedIntoRebuilt)
                    rebuilt.Add(quantity);

                continue;
            }

            var data = new List<ReagentData>();
            if (quantity.Reagent.Data is { } existing)
            {
                foreach (var dataEntry in existing)
                {
                    if (dataEntry is not VirusData)
                        data.Add(dataEntry.Clone());
                }
            }

            foreach (var genome in genomes)
                data.Add(new VirusData(genome));

            var updated = new ReagentQuantity(
                new ReagentId(quantity.Reagent.Prototype.Id, data),
                quantity.Quantity);
            changed = true;

            var merged = false;
            for (var i = 0; i < rebuilt.Count; i++)
            {
                if (rebuilt[i].Reagent != updated.Reagent)
                    continue;

                rebuilt[i] = new ReagentQuantity(updated.Reagent, rebuilt[i].Quantity + updated.Quantity);
                merged = true;
                break;
            }

            if (!merged)
                rebuilt.Add(updated);
        }

        if (!changed)
            return false;

        solution.Contents.Clear();
        solution.Contents.AddRange(rebuilt);
        solution.ValidateSolution();
        return changed;
    }

    private static bool HasMatchingVirusData(ReagentId reagent, List<string> targetIds)
    {
        var index = 0;
        if (reagent.Data is { } existing)
        {
            foreach (var dataEntry in existing)
            {
                if (dataEntry is not VirusData virus)
                    continue;

                if (index >= targetIds.Count
                    || virus.Genome.GetGenomeId() != targetIds[index])
                    return false;

                index++;
            }
        }

        return index == targetIds.Count;
    }

    private static bool HasVirusData(ReagentId reagent)
    {
        if (reagent.Data is not { } data)
            return false;

        return data.Any(entry => entry is VirusData);
    }
}
