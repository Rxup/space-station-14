using Robust.Shared.GameStates;

namespace Content.Shared.Backmen.Circulation;

/// <summary>
/// Marks a VeinsDamage trauma with the vessel that was actually injured.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BloodVesselTraumaComponent : Component
{
    [DataField, AutoNetworkedField]
    public BloodVesselKind Kind = BloodVesselKind.Vein;
}
