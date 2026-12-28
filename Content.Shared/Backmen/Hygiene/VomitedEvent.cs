using Content.Shared.Chemistry.Components;

namespace Content.Shared.Medical;

/// <summary>
/// Raised after an entity has vomited and the vomit solution reached the floor.
/// </summary>
[ByRefEvent]
public record struct VomitedEvent(EntityUid Uid, Solution Solution);
