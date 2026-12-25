using Content.Shared.Body;
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.Backmen.Surgery.Effects.Step;

/// <summary>
/// Changes an organ's integrity on a successful surgery step. Positive amounts damage the
/// organ; negative amounts heal its integrity modifiers.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class SurgeryOrganDamageEffectComponent : Component
{
    [DataField(required: true)]
    public ProtoId<OrganCategoryPrototype> Category = "Brain";

    [DataField]
    public FixedPoint2 Amount = 10;

    [DataField]
    public string ModifierIdentifier = "SurgeryOrganDamage";
}
