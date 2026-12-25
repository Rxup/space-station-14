using Content.Shared.Backmen.Body.Systems; // backmen: body
using Robust.Shared.Containers;
using Robust.Shared.GameStates;

namespace Content.Shared.Body;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
// start-backmen: body
[Access(typeof(BodySystem), typeof(BkmBodySharedSystem))]
// end-backmen: body
public sealed partial class BodyComponent : Component
{
    public const string ContainerID = "body_organs";

    /// <summary>
    /// The actual container with entities with <see cref="OrganComponent" /> in it
    /// </summary>
    [ViewVariables]
    public Container? Organs;

    // start-backmen: nerve-organ-reference
    /// <summary>
    /// The organ that currently provides this body's nerve system, usually the brain.
    /// Maintained alongside organ container insertion/removal so nerve lookups stay O(1).
    /// </summary>
    [AutoNetworkedField, ViewVariables]
    public EntityUid? NerveOrgan;
    // end-backmen: nerve-organ-reference
}

/// <summary>
/// Raised on organ entity, when it is inserted into a body
/// </summary>
[ByRefEvent]
public readonly record struct OrganGotInsertedEvent(EntityUid Target);

/// <summary>
/// Raised on organ entity, when it is removed from a body
/// </summary>
[ByRefEvent]
public readonly record struct OrganGotRemovedEvent(EntityUid Target);

/// <summary>
/// Raised on body entity, when an organ is inserted into it
/// </summary>
[ByRefEvent]
public readonly record struct OrganInsertedIntoEvent(EntityUid Organ);

/// <summary>
/// Raised on body entity, when an organ is removed from it
/// </summary>
[ByRefEvent]
public readonly record struct OrganRemovedFromEvent(EntityUid Organ);
