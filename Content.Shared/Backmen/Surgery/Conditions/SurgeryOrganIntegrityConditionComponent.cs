using Content.Shared.Body;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.Medical.Surgery.Conditions;

/// <summary>
/// Requires an organ of the given category to be damaged or healthy.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class SurgeryOrganIntegrityConditionComponent : Component
{
    [DataField(required: true)]
    public ProtoId<OrganCategoryPrototype> Category = "Brain";

    [DataField]
    public bool Inverted;
}
