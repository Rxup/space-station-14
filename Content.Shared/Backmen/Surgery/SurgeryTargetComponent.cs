using Robust.Shared.GameStates;
using Robust.Shared.ViewVariables;

namespace Content.Shared.Backmen.Surgery;

[RegisterComponent, NetworkedComponent]
public sealed partial class SurgeryTargetComponent : Component
{
    /// <summary>
    /// Whether this entity can perform surgery on others.
    /// </summary>
    [DataField]
    public bool CanOperate = true;

    /// <summary>
    /// Whether surgery can be performed on this entity.
    /// </summary>
    [DataField]
    public bool CanBeOperatedOn = true;

    /// <summary>
    ///     Target parts on which each surgery's first step has actually completed.
    ///     Later steps must use a part from this set, so surgery-level conditions
    ///     (which may legitimately become false after the first step) cannot be
    ///     bypassed by pointing the rest of an operation at another body part.
    /// </summary>
    [ViewVariables]
    public readonly Dictionary<EntityUid, HashSet<EntityUid>> SurgeryTargetParts = new();
}
