using Content.Shared.Backmen.Virology;
using Robust.Shared.Serialization;

namespace Content.Shared.Chemistry.Reagent;

// Backmen addition: carries a dynamic virus genome in blood reagent data.
[ImplicitDataDefinitionForInheritors, Serializable, NetSerializable]
public sealed partial class VirusData : ReagentData
{
    [DataField]
    public VirusGenome Genome = new();

    public VirusData()
    {
    }

    public VirusData(VirusGenome genome)
    {
        Genome = genome.Clone();
    }

    public override ReagentData Clone()
    {
        return new VirusData(Genome);
    }

    public override bool Equals(ReagentData? other)
    {
        return other is VirusData virus
            && Genome.GetGenomeId() == virus.Genome.GetGenomeId();
    }

    public override int GetHashCode()
    {
        return Genome.GetGenomeId().GetHashCode();
    }
}
