using System.Linq;
using Content.Shared.Chemistry.Reagent;

namespace Content.Shared.Body.Events;

/// <summary>
/// Event called by <see cref="Content.Shared.Metabolism.MetabolizerSystem"/> to get a list of
/// blood like reagents for metabolism to skip.
/// </summary>
[ByRefEvent]
public readonly record struct MetabolismExclusionEvent()
{
    public readonly List<ReagentId> Reagents = [];

    /// <summary>
    /// Checks whether a reagent should be skipped by metabolism. Pathogen metadata
    /// such as <see cref="VirusData"/> is ignored when comparing blood identity:
    /// it is stored on the same reagent id as the host's blood and must not make
    /// that blood look like a foreign transfusion.
    /// </summary>
    public bool IsExcluded(ReagentId reagent)
    {
        foreach (var excluded in Reagents)
        {
            if (excluded.Prototype != reagent.Prototype)
                continue;

            if (excluded.Equals(reagent))
                return true;

            var excludedData = excluded.Data?.Where(entry => entry is not VirusData).ToList() ?? new List<ReagentData>();
            var reagentData = reagent.Data?.Where(entry => entry is not VirusData).ToList() ?? new List<ReagentData>();

            if (excludedData.Count != reagentData.Count)
                continue;

            if (excludedData.Except(reagentData).Any() || reagentData.Except(excludedData).Any())
                continue;

            return true;
        }

        return false;
    }
}
