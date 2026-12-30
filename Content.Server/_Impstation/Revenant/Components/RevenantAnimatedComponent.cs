using Content.Server._Impstation.Revenant.EntitySystems;
using Robust.Shared.GameStates;
using Robust.Shared.Physics;

namespace Content.Server._Impstation.Revenant.Components;

[RegisterComponent, NetworkedComponent]
[Access(typeof(RevenantAnimatedSystem))]
[AutoGenerateComponentPause]
public sealed partial class RevenantAnimatedComponent : Component
{
    [ViewVariables(VVAccess.ReadOnly)]
    public EntityUid? Revenant;

    public List<Component> AddedComponents = new();

    [AutoPausedField]
    public TimeSpan? EndTime;
}

/// <summary>
/// Remembers the body type of an entity animated by a revenant so it can be restored
/// when the temporary movement components are removed.
/// </summary>
[RegisterComponent, Access(typeof(RevenantAnimatedSystem))]
public sealed partial class RevenantAnimatedBodyTypeComponent : Component
{
    public BodyType OriginalBodyType;
}
