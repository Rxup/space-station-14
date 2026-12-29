using Content.Shared.Storage;
using Robust.Shared.Containers;

namespace Content.Shared.Backmen.Laundry;

/// <summary>
/// Shared washing machine checks that must also run on the predicting client.
/// </summary>
public sealed partial class WashingMachineSystem : EntitySystem
{
    [SubscribeLocalEvent]
    private void OnStorageInteractUsing(Entity<SharedWashingMachineComponent> ent, ref StorageInteractUsingAttemptEvent args)
    {
        if (ent.Comp.IsRunning)
            args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnContainerInserting(Entity<SharedWashingMachineComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (ent.Comp.IsRunning && args.Container.ID == "storagebase")
            args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnStackMergeAttempt(Entity<SharedWashingMachineComponent> ent, ref StorageStackMergeAttemptEvent args)
    {
        if (ent.Comp.IsRunning)
            args.Cancelled = true;
    }
}
