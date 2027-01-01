using Content.Shared.Backmen.Virology;
using Robust.Shared.Prototypes;

namespace Content.Server.Backmen.Virology;

/// <summary>
/// Gives dynamic strains stable display names for the round.
/// </summary>
public sealed class VirusRegistrySystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _prototype = default!;

    private readonly Dictionary<string, string> _names = new();

    public string GetOrCreateName(VirusGenome genome)
    {
        var id = genome.GetGenomeId();
        if (_names.TryGetValue(id, out var name))
            return name;

        if (genome.LegacyDisease is { } legacy
            && _prototype.TryIndex(legacy, out var disease))
        {
            name = Loc.GetString(disease.Name);
        }
        else
        {
            name = Loc.GetString("virus-strain-unknown-name", ("code", GetShortCode(id)));
        }

        _names[id] = name;
        return name;
    }

    public string GetName(VirusGenome genome)
    {
        return GetOrCreateName(genome);
    }

    private static string GetShortCode(string genomeId)
    {
        var hash = 2166136261u;
        foreach (var character in genomeId)
            hash = unchecked((hash ^ character) * 16777619u);

        return (hash & 0xFFFFFF).ToString("X6");
    }
}
