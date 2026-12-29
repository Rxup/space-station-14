using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared.Backmen.Emoting.Interactions.Leaning;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WallLeaningComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Wall;

    [DataField, AutoNetworkedField]
    public float Distance = 0.15f;

    [DataField, AutoNetworkedField]
    public Angle Tilt = Angle.FromDegrees(8);

    [DataField, AutoNetworkedField]
    public float TiltPivotHeight = 0.4f;

    [ViewVariables]
    public Vector2 AppliedOffset;

    [ViewVariables]
    public Angle AppliedRotation;
}
