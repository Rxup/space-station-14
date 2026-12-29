using Content.Server.Backmen.Hygiene;
using Content.Shared.Backmen.Laundry;
using Content.Shared.Destructible;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Repairable;
using Content.Shared.Storage;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server.Backmen.Laundry;

public sealed partial class LaundrySystem : SharedLaundrySystem
{
    [Dependency] private SharedAppearanceSystem _appearanceSystem = default!;
    [Dependency] private SharedContainerSystem _containerSystem = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StainSystem _stains = default!;
    [Dependency] private EntityQuery<InventoryComponent> _inventoryQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SharedWashingMachineComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<SharedWashingMachineComponent, BreakageEventArgs>(OnBreak);
        SubscribeLocalEvent<SharedWashingMachineComponent, RepairedEvent>(OnRepaired);
        SubscribeLocalEvent<SharedWashingMachineComponent, EntInsertedIntoContainerMessage>(OnContainerModifiedInserted);
        SubscribeLocalEvent<SharedWashingMachineComponent, EntRemovedFromContainerMessage>(OnContainerModifiedRemoved);
        SubscribeLocalEvent<SharedWashingMachineComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        SubscribeLocalEvent<SharedWashingMachineComponent, StorageInteractUsingAttemptEvent>(OnStorageInteractUsing);
        SubscribeLocalEvent<SharedWashingMachineComponent, ContainerIsInsertingAttemptEvent>(OnContainerInserting);
        SubscribeLocalEvent<SharedWashingMachineComponent, StorageStackMergeAttemptEvent>(OnStackMergeAttempt);

    }

    private void OnMapInit(Entity<SharedWashingMachineComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.IsBroken)
            _appearanceSystem.SetData(ent.Owner, WashingMachineVisualState.Broken, true);

        if (!_containerSystem.TryGetContainer(ent.Owner, "storagebase", out var container))
            return;

        _appearanceSystem.SetData(ent.Owner, StorageVisuals.HasContents, container.ContainedEntities.Count > 0);
    }

    private void OnBreak(Entity<SharedWashingMachineComponent> ent, ref BreakageEventArgs args)
    {
        if (ent.Comp.IsRunning)
            Stop(ent, false);

        ent.Comp.IsBroken = true;
        _appearanceSystem.SetData(ent.Owner, WashingMachineVisualState.Broken, true);
    }

    private void OnRepaired(Entity<SharedWashingMachineComponent> ent, ref RepairedEvent args)
    {
        if (!ent.Comp.IsBroken)
            return;

        ent.Comp.IsBroken = false;
        _appearanceSystem.SetData(ent.Owner, WashingMachineVisualState.Broken, false);
    }

    private void OnContainerModifiedInserted(Entity<SharedWashingMachineComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        OnContainerModified(ent, args.Container);
    }

    private void OnContainerModifiedRemoved(Entity<SharedWashingMachineComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        OnContainerModified(ent, args.Container);
    }

    private void OnContainerModified(Entity<SharedWashingMachineComponent> ent, BaseContainer container)
    {
        if (container.ID == "storagebase")
            _appearanceSystem.SetData(ent.Owner, StorageVisuals.HasContents, container.ContainedEntities.Count > 0);
    }

    private void OnGetVerbs(Entity<SharedWashingMachineComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || ent.Comp.IsRunning)
            return;

        if (!_containerSystem.TryGetContainer(ent, "storagebase", out var container) || container.ContainedEntities.Count == 0)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("washing-machine-start-verb"),
            Act = () => TryStart(ent, user),
        });
    }

    private void OnStorageInteractUsing(Entity<SharedWashingMachineComponent> ent, ref StorageInteractUsingAttemptEvent args)
    {
        if (ent.Comp.IsRunning)
            args.Cancelled = true;
    }

    private void OnContainerInserting(Entity<SharedWashingMachineComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (ent.Comp.IsRunning && args.Container.ID == "storagebase")
            args.Cancel();
    }

    private void OnStackMergeAttempt(Entity<SharedWashingMachineComponent> ent, ref StorageStackMergeAttemptEvent args)
    {
        if (ent.Comp.IsRunning)
            args.Cancelled = true;
    }

    public bool TryStart(Entity<SharedWashingMachineComponent> ent, EntityUid user)
    {
        if (ent.Comp.IsRunning)
            return false;

        if (ent.Comp.IsBroken)
        {
            _popup.PopupEntity(Loc.GetString("washing-machine-broken"), ent, user);
            return false;
        }

        if (!_containerSystem.TryGetContainer(ent, "storagebase", out var container) || container.ContainedEntities.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("washing-machine-empty"), ent, user);
            return false;
        }

        ent.Comp.IsRunning = true;
        ent.Comp.EndTime = _timing.CurTime + ent.Comp.Duration;
        ent.Comp.Stream = _audio.PlayPvs(ent.Comp.RunningSound, ent)?.Entity;
        _popup.PopupEntity(Loc.GetString("washing-machine-start"), ent, user);
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<SharedWashingMachineComponent>();
        while (query.MoveNext(out var uid, out var machine))
        {
            if (!machine.IsRunning || now < machine.EndTime)
                continue;

            Stop((uid, machine), true);
        }
    }

    private void Stop(Entity<SharedWashingMachineComponent> ent, bool finished)
    {
        ent.Comp.IsRunning = false;
        ent.Comp.Stream = _audio.Stop(ent.Comp.Stream);

        if (finished)
        {
            if (_containerSystem.TryGetContainer(ent, "storagebase", out var container))
            {
                var items = new EntityUid[container.ContainedEntities.Count];
                for (var i = 0; i < items.Length; i++)
                    items[i] = container.ContainedEntities[i];
                foreach (var item in items)
                {
                    if (_inventoryQuery.HasComp(item))
                        _stains.WashMob(item, 1f, true);
                    else
                        _stains.Wash(item, 1f);

                    _stains.CleanResidue(item, ent.Comp.ResidueWash);
                    _stains.CleanForensics(item, true, true, true, true);
                }
            }

            _audio.PlayPvs(ent.Comp.DoneSound, ent);
        }
    }
}
