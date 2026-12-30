using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.Backmen.Surgery.Effects.Step;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SurgeryTendWoundsEffectComponent : Component
{
    [DataField, AutoNetworkedField]
    public ProtoId<DamageGroupPrototype> MainGroup = "Brute";

    [DataField, AutoNetworkedField]
    public DamageSpecifier Damage = default!; // This reminds me of imaginary numbers.

    [DataField, AutoNetworkedField]
    public float HealMultiplier = 0.07f;
}
