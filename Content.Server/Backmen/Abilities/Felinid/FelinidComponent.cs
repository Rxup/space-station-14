using Robust.Shared.Prototypes;

namespace Content.Server.Backmen.Abilities.Felinid;

[RegisterComponent]
public sealed partial class FelinidComponent : Component
{
    /// <summary>
    /// The hairball prototype to use.
    /// </summary>
    [DataField("hairballPrototype")]
    public EntProtoId HairballPrototype = "Hairball";

    public EntityUid? HairballAction = null;

    public EntityUid? EatMouse = null;

    public EntityUid? PotentialTarget = null;
}
