using Robust.Shared.GameObjects;

namespace Content.Shared.Backmen.Laundry;

/// <summary>
/// Raised on a storage entity before stackable items merge into existing stacks.
/// Allows listeners to veto the merge without going through container insertion.
/// </summary>
public sealed class StorageStackMergeAttemptEvent : CancellableEntityEventArgs
{
    public readonly EntityUid Inserting;

    public StorageStackMergeAttemptEvent(EntityUid inserting)
    {
        Inserting = inserting;
    }
}
