namespace Content.Shared.Backmen.Medical;

/// <summary>
/// Raised on a healing item after it successfully treated a body part.
/// </summary>
public readonly record struct HealingAppliedEvent(EntityUid User, EntityUid Target, EntityUid Woundable);
