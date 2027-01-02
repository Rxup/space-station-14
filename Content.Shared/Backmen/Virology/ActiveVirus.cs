using Content.Shared.Backmen.Disease;

namespace Content.Shared.Backmen.Virology;

/// <summary>
/// Runtime state of one dynamic virus on a host. This is server-only mutable
/// data; the genome itself is the stable, copyable part of the strain.
/// </summary>
public sealed class ActiveVirus
{
    public VirusGenome Genome = new();
    public VirusProperties Properties;
    public int Stage = 1;
    public float Accumulator;
    public bool Peaked;
    public float PeakedCycles;
    public bool Carrier;
    public float TotalSeconds;
    public bool HalfStage;
    public List<VirusSymptomRuntime> SymptomStates = new();

    /// <summary>
    /// Cloned classic diseases used by legacy-wrapper symptoms. Runtime only.
    /// </summary>
    public Dictionary<string, DiseasePrototype> LegacyDiseases = new();
}

public sealed class VirusSymptomRuntime
{
    public float Timer;
    public bool Remedied;
}
