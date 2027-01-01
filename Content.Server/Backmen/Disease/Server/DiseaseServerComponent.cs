using Content.Shared.Backmen.Disease;
using Content.Shared.Backmen.Virology;

namespace Content.Server.Backmen.Disease.Server;

[RegisterComponent]
public sealed partial class DiseaseServerComponent : Component
{
    /// <summary>
    /// Which diseases this server has information on.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite)]
    public List<DiseasePrototype> Diseases = new();

    /// <summary>
    /// Dynamic virus strains discovered on this station network.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite)]
    public List<VirusGenome> VirusGenomes = new();
}
