using Content.Shared.Damage.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.Backmen.EntityHealthBar;

/// <summary>
/// This component allows you to see health bars above damageable mobs.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class BkmShowHealthBarsComponent : Component
{
    /// <summary>
    /// If null, displays all health bars.
    /// If not null, displays health bars of only that damage container.
    /// </summary>

    [AutoNetworkedField]
    [DataField("damageContainers")]
    public List<ProtoId<DamageContainerPrototype>> DamageContainers = new();

    public override bool SendOnlyToOwner => true;
}
