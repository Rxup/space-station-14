using Robust.Shared.GameStates;

namespace Content.Shared.Backmen.Medical;

/// <summary>
/// Marks a healing item as a bandage: a successful application leaves a
/// temporary dressing on the treated body part.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class BandageComponent : Component
{
    [DataField]
    public TimeSpan Duration = TimeSpan.FromMinutes(5);
}
