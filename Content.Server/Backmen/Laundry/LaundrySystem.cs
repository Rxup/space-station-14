using System.Linq;
using Content.Server.Backmen.Hygiene;
using Content.Shared.Backmen.Laundry;
using Content.Shared.Destructible;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server.Backmen.Laundry;

public sealed partial class LaundrySystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearanceSystem = default!;
    [Dependency] private SharedContainerSystem _containerSystem = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StainSystem _stains = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SharedWashingMachineComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<SharedWashingMachineComponent, BreakageEventArgs>(OnBreak);
        SubscribeLocalEvent<SharedWashingMachineComponent, EntInsertedIntoContainerMessage>(OnContainerModified);
        SubscribeLocalEvent<SharedWashingMachineComponent, EntRemovedFromContainerMessage>(OnContainerModified);
        SubscribeLocalEvent<SharedWashingMachineComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        SubscribeLocalEvent<SharedWashingMachineComponent, StorageInteractUsingAttemptEvent>(OnStorageInteractUsing);
        SubscribeLocalEvent<SharedWashingMachineComponent, ContainerIsInsertingAttemptEvent>(OnContainerInserting);
        SubscribeLocalEvent<SharedWashingMachineComponent, StorageStackMergeAttemptEvent>(OnStackMergeAttempt);

    }

    private void OnMapInit(EntityUid uid, SharedWashingMachineComponent component, MapInitEvent args)
    {
        if (MetaData(uid).EntityPrototype?.ID == "WashingMachineBroken")
            _appearanceSystem.SetData(uid, WashingMachineVisualState.Broken, true);

        if (!_containerSystem.TryGetContainer(uid, "storagebase", out var container))
            return;

        _appearanceSystem.SetData(uid, StorageVisuals.HasContents, container.ContainedEntities.Count > 0);
    }

    private void OnBreak(EntityUid uid, SharedWashingMachineComponent component, BreakageEventArgs args)
    {
        if (component.IsRunning)
            Stop((uid, component), false);

        _appearanceSystem.SetData(uid, WashingMachineVisualState.Broken, true);
    }

    private void OnContainerModified(EntityUid uid, SharedWashingMachineComponent component, ContainerModifiedMessage args)
    {
        if (args.Container.ID == "storagebase")
            _appearanceSystem.SetData(uid, StorageVisuals.HasContents, args.Container.ContainedEntities.Count > 0);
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
            args.Cancel();
    }

    public bool TryStart(Entity<SharedWashingMachineComponent> ent, EntityUid user)
    {
        if (ent.Comp.IsRunning)
            return false;

        if (_appearanceSystem.TryGetData<bool>(ent, WashingMachineVisualState.Broken, out var broken) && broken)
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
                foreach (var item in container.ContainedEntities.ToArray())
                {
                    if (HasComp<InventoryComponent>(item))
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
