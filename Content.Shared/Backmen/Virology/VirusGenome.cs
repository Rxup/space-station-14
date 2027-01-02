using System.Linq;
using Content.Shared.Backmen.Disease;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.Backmen.Virology;

[DataDefinition, Serializable, NetSerializable]
public sealed partial class VirusGenome
{
    public const int MaxSymptoms = 2;

    /// <summary>
    /// Normal strains and mixing are capped by <see cref="MaxSymptoms"/>, but
    /// mutation may accumulate more than two symptoms.
    /// </summary>
    public const int MaxMutatedSymptoms = 4;

    /// <summary>
    /// Maximum number of active severe symptoms in a mutated strain.
    /// </summary>
    public const int MaxMutatedSevereSymptoms = 2;

    /// <summary>
    /// Symptom severity from which it counts as severe for mutation limits.
    /// </summary>
    public const int SevereSymptomThreshold = 3;

    [DataField("genes")]
    public List<VirusGene> Genes = new();

    /// <summary>
    /// Classic disease that supplied this genome, if it has not been
    /// mutated or mixed into a new strain yet.
    /// </summary>
    [DataField("legacyDisease")]
    public ProtoId<DiseasePrototype>? LegacyDisease;

    public VirusGenome()
    {
    }

    public VirusGenome(IEnumerable<VirusGene> genes)
    {
        Genes = genes.ToList();
    }

    public VirusGenome Clone()
    {
        return new VirusGenome(Genes)
        {
            LegacyDisease = LegacyDisease,
        };
    }

    public string GetGenomeId()
    {
        if (Genes.Count == 0)
            return "EMPTY";

        var ids = new List<string>(Genes.Count);
        foreach (var gene in Genes)
        {
            var id = gene.Symptom.Id;
            if (gene.Neutered)
                id += "N";
            ids.Add(id);
        }

        ids.Sort(StringComparer.Ordinal);
        var genes = string.Join(':', ids);
        return LegacyDisease is { } legacy
            ? $"{legacy.Id}:{genes}"
            : genes;
    }

    public bool HasSymptom(ProtoId<VirusSymptomPrototype> symptom)
    {
        return Genes.Any(gene => gene.Symptom == symptom);
    }

    public void Deduplicate()
    {
        var seen = new HashSet<ProtoId<VirusSymptomPrototype>>();
        for (var i = Genes.Count - 1; i >= 0; i--)
        {
            if (seen.Add(Genes[i].Symptom))
                continue;

            Genes.RemoveAt(i);
        }
    }

    public void Normalize()
    {
        Deduplicate();
        if (Genes.Count > MaxSymptoms)
            Genes.RemoveRange(MaxSymptoms, Genes.Count - MaxSymptoms);
    }

    public VirusProperties GetProperties(IPrototypeManager prototype)
    {
        return VirusGenomeEvaluator.Compute(this, prototype);
    }
}

[DataDefinition, Serializable, NetSerializable]
public partial record struct VirusGene
{
    [DataField]
    public ProtoId<VirusSymptomPrototype> Symptom;

    [DataField]
    public bool Neutered;

    public VirusGene(ProtoId<VirusSymptomPrototype> symptom, bool neutered = false)
    {
        Symptom = symptom;
        Neutered = neutered;
    }
}

public enum VirusStat : byte
{
    Resistance,
    Stealth,
    StageSpeed,
    Transmissibility,
}

public enum VirusSpreadMode : byte
{
    None,
    Blood,
    Fluids,
    Skin,
    Airborne,
}

[Flags]
public enum VirusTransmissionRoutes : byte
{
    None = 0,
    Blood = 1,
    Contact = 2,
    Air = 4,
}

public readonly record struct VirusProperties(
    int Resistance,
    int Stealth,
    int StageSpeed,
    int Transmissibility,
    float Severity,
    VirusSpreadMode Spread);

public static class VirusGenomeEvaluator
{
    private const int MaxStageSpeed = 6;
    private const int MaxTransmissibility = 11;
    private const int MaxResistance = 12;
    private const int MaxStealth = 8;

    public static VirusProperties Compute(VirusGenome genome, IPrototypeManager prototype)
    {
        var resistance = 0;
        var stealth = 0;
        var stageSpeed = 0;
        var transmissibility = 0;
        var severity = 0f;

        foreach (var gene in genome.Genes)
        {
            if (!prototype.TryIndex(gene.Symptom, out var symptom))
                continue;

            resistance += symptom.Resistance;
            stealth += symptom.Stealth;
            stageSpeed += symptom.StageSpeed;
            transmissibility += symptom.Transmissibility;

            if (!gene.Neutered)
                severity += symptom.Severity;
        }

        // Keep additive symptom stats from turning a large mutation into an
        // instant, ultra-contagious strain. The caps are intentionally below
        // their natural additive ceilings.
        resistance = Math.Clamp(resistance, -5, MaxResistance);
        stealth = Math.Clamp(stealth, -5, MaxStealth);
        stageSpeed = Math.Clamp(stageSpeed, -10, MaxStageSpeed);
        transmissibility = Math.Clamp(transmissibility, 0, MaxTransmissibility);

        if (severity > 0f)
        {
            severity += resistance / 12f;
            severity += stageSpeed / 11f;
            severity += transmissibility / 8f;
            severity /= 2f;
            severity = Math.Clamp(severity, 1f, 7f);
        }

        var spread = transmissibility switch
        {
            >= 11 => VirusSpreadMode.Airborne,
            >= 7 => VirusSpreadMode.Skin,
            >= 3 => VirusSpreadMode.Fluids,
            _ => VirusSpreadMode.Blood,
        };

        return new VirusProperties(
            resistance,
            stealth,
            stageSpeed,
            transmissibility,
            severity,
            spread);
    }

    /// <summary>
    /// Human-readable-ish set of routes by which the strain can be passed on.
    /// Blood is always a route because the virus is stored in blood reagent data.
    /// </summary>
    public static VirusTransmissionRoutes GetTransmissionRoutes(
        VirusGenome genome,
        IPrototypeManager prototype)
    {
        var properties = Compute(genome, prototype);
        var routes = VirusTransmissionRoutes.Blood;

        if (properties.Spread >= VirusSpreadMode.Fluids)
            routes |= VirusTransmissionRoutes.Contact;

        foreach (var gene in genome.Genes)
        {
            if (gene.Neutered || !prototype.TryIndex(gene.Symptom, out var symptom))
                continue;

            if (symptom.Kind != VirusSymptomKind.None || symptom.SpreadsByAir)
                routes |= VirusTransmissionRoutes.Air;
        }

        return routes;
    }
}
