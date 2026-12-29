namespace Content.Shared.Backmen.Hygiene;

/// <summary>
/// Raised when a bleeding bloodstream ticks and is about to lose blood.
/// </summary>
[ByRefEvent]
public readonly record struct BloodstreamBleedTickEvent(EntityUid Uid, float BleedAmount);
