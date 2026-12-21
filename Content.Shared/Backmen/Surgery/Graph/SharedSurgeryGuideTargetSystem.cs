using Content.Shared.Popups;
using Content.Shared.Backmen.CCVar;
using Content.Shared.Buckle.Components;
using Content.Shared.Standing;
using Content.Shared.Verbs;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.Shared.Backmen.Surgery.Graph;

public abstract partial class SharedSurgeryGuideTargetSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedUserInterfaceSystem _userInterface = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private StandingStateSystem _standingState = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SurgeryGuideToolComponent, GetVerbsEvent<UtilityVerb>>(OnGetVerbs);

        Subs.BuiEvents<SurgeryGuideTargetComponent>(SurgeryGuideUiKey.Key,
                sub =>
                {
                    sub.Event<SurgeryGuideStartSurgeryMessage>(OnStartSurgery);
                    sub.Event<SurgeryGuideStartCleanupMessage>(OnStartCleanup);
                });
    }

    private void OnGetVerbs(Entity<SurgeryGuideToolComponent> ent, ref GetVerbsEvent<UtilityVerb> args)
    {
        if (!args.CanAccess
            || !args.CanInteract
            || !HasComp<SurgeryGuideTargetComponent>(args.Target)
            || !CanUseGuide(args.User, args.Target)
            || !IsLyingDown(args.Target))
            return;

        var @event = args;
        args.Verbs.Add(new UtilityVerb()
        {
            Act = () =>
            {
                _userInterface.OpenUi(@event.Target, SurgeryGuideUiKey.Key, @event.User);
            },
            Text = Loc.GetString("verb-perform-surgery"),
        });
    }

    protected virtual void OnStartSurgery(Entity<SurgeryGuideTargetComponent> ent, ref SurgeryGuideStartSurgeryMessage args)
    {
        _userInterface.CloseUi(ent.Owner, SurgeryGuideUiKey.Key, args.Actor);
        _popup.PopupPredictedCursor(Loc.GetString("surgery-examine-for-instructions"), args.Actor);
    }

    protected virtual void OnStartCleanup(Entity<SurgeryGuideTargetComponent> ent, ref SurgeryGuideStartCleanupMessage args)
    {
        _userInterface.CloseUi(ent.Owner, SurgeryGuideUiKey.Key, args.Actor);
        _popup.PopupPredictedCursor(Loc.GetString("surgery-examine-for-instructions"), args.Actor);
    }

    /// <summary>
    /// Mirrors the legacy surgery entry checks so the guide cannot bypass disabled
    /// operator/patient flags or the self-surgery option.
    /// </summary>
    protected bool CanUseGuide(EntityUid user, EntityUid target)
    {
        if (TryComp<SurgeryTargetComponent>(user, out var userSurgery) && !userSurgery.CanOperate)
            return false;

        if (TryComp<SurgeryTargetComponent>(target, out var targetSurgery) && !targetSurgery.CanBeOperatedOn)
            return false;

        return user != target || _config.GetCVar(CCVars.CanOperateOnSelf);
    }

    protected bool IsLyingDown(EntityUid entity)
    {
        if (_standingState.IsDown(entity))
            return true;

        if (TryComp(entity, out BuckleComponent? buckle)
            && TryComp(buckle.BuckledTo, out StrapComponent? strap))
        {
#pragma warning disable RA0002
            var rotation = strap.Rotation;
#pragma warning restore RA0002
            if (rotation.GetCardinalDir() is Direction.West or Direction.East)
                return true;
        }

        return false;
    }
}
