using Robust.Shared.GameStates;

namespace Content.Shared.Backmen.Body;

/// <summary>
///     Marks an organ destroyed beyond surgical repair. It cannot be reattached,
///     even though its entity still exists as a piece of tissue.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DestroyedOrganComponent : Component;
