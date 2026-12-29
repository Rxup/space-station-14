namespace Content.Shared.Backmen.Laundry;

/// <summary>
/// Raised on a storage entity before stackable items merge into existing stacks.
/// Allows listeners to veto the merge without going through container insertion.
/// </summary>
[ByRefEvent]
public record struct StorageStackMergeAttemptEvent(EntityUid Inserting, bool Cancelled = false);
