namespace Content.Shared.Backmen.Body.OrganRelations;

/// <summary>
/// Raised on the child organ after it has been linked to a parent organ.
/// </summary>
[ByRefEvent]
public readonly record struct OrganRelationAddedEvent(EntityUid Parent, EntityUid Child);

/// <summary>
/// Raised on the child organ after it has been unlinked from its parent organ.
/// </summary>
[ByRefEvent]
public readonly record struct OrganRelationRemovedEvent(EntityUid Parent, EntityUid Child);
