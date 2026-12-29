namespace Content.Shared.Backmen.Hygiene;

/// <summary>
/// Raised when an entity has been cleaned with soap or a cloth.
/// </summary>
[ByRefEvent]
public readonly record struct ForensicsCleanedEvent(EntityUid Target);
