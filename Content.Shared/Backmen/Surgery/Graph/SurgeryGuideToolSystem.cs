using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Tools.Components;
using Content.Shared.Whitelist;

namespace Content.Shared.Backmen.Surgery.Graph;

// this code needs to use predicted popups when construction gets predicted
public sealed partial class SurgeryGuideToolSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _entityWhitelist = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standingState = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SurgeryGuideToolComponent, ToolUseAttemptEvent>(OnToolAttemptUse);
    }

    private void OnToolAttemptUse(Entity<SurgeryGuideToolComponent> ent, ref ToolUseAttemptEvent args)
    {
        if (args.Target is not { } target || !HasComp<SurgeryGuideTargetComponent>(target))
            return;

        if (_inventory.TryGetContainerSlotEnumerator(target, out var enumerator, ent.Comp.SlotsToCheck))
        {
            while (enumerator.MoveNext(out var slot))
            {
                if (slot.ContainedEntity is not { } contained)
                    continue;

                // Missing whitelist must not silently allow every piece of clothing: by default
                // the patient has to be stripped unless the garment is explicitly OperatableClothing.
                if (ent.Comp.Whitelist is not null
                    && _entityWhitelist.CheckBoth(contained, ent.Comp.Blacklist, ent.Comp.Whitelist))
                    continue;

                _popup.PopupCursor(Loc.GetString(ent.Comp.SlotsDenialPopup, ("target", args.Target), ("clothing", contained)), args.User);
                args.Cancel();
                return;
            }
        }

        if (!_standingState.IsDown(target))
        {
            _popup.PopupCursor(Loc.GetString(ent.Comp.DownDenialPopup, ("target", args.Target)), args.User);
            args.Cancel();
            return;
        }
    }
}
