namespace Content.Server.Backmen.Disease.Components;

[RegisterComponent]
public sealed partial class DiseaseDiagnoserComponent : Component
{
    /// <summary>
    /// Virus genomes for which this analyzer has already produced a research
    /// disk, so a non-consuming vial cannot be rewarded repeatedly without a
    /// station disease server.
    /// </summary>
    [ViewVariables]
    public HashSet<string> RewardedVirusGenomes = new();
}
