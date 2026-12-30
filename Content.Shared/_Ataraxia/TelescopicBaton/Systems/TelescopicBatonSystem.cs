using Content.Shared.Damage.Events;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Backmen.Standing;
using Content.Shared.Standing;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Stunnable;
using Robust.Shared.Containers;

namespace Content.Shared._Ataraxia.TelescopicBaton;

public sealed partial class TelescopicBatonSystem : EntitySystem
{
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private ItemToggleSystem _itemToggle = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private SharedLayingDownSystem _layingDown = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TelescopicBatonComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<TelescopicBatonComponent, StaminaDamageOnHitAttemptEvent>(OnStaminaHitAttempt);
        SubscribeLocalEvent<TelescopicBatonComponent, ItemToggledEvent>(ToggleDone);
        SubscribeLocalEvent<TelescopicBatonComponent, StaminaMeleeHitEvent>(OnHit);
        SubscribeLocalEvent<TelescopicBatonComponent, ItemToggleActivateAttemptEvent>(OnToggleAttempt);
        SubscribeLocalEvent<TelescopicBatonComponent, ItemToggleDeactivateAttemptEvent>(OnToggleAttempt);
    }

    // start-backmen: telescopic-baton-container
    private void OnToggleAttempt(Entity<TelescopicBatonComponent> entity, ref ItemToggleActivateAttemptEvent args)
    {
        CancelIfStored(entity, args.User, ref args.Cancelled, ref args.Silent);
    }

    private void OnToggleAttempt(Entity<TelescopicBatonComponent> entity, ref ItemToggleDeactivateAttemptEvent args)
    {
        CancelIfStored(entity, args.User, ref args.Cancelled, ref args.Silent);
    }

    private void CancelIfStored(Entity<TelescopicBatonComponent> entity, EntityUid? user, ref bool cancelled, ref bool silent)
    {
        if (!_container.IsEntityInContainer(entity.Owner))
            return;

        // Hands use container slots too; item toggles must still work while held.
        if (user != null && _hands.IsHolding(user.Value, entity.Owner))
            return;

        cancelled = true;
        silent = true;
    }
    // end-backmen: telescopic-baton-container

    private void OnHit(Entity<TelescopicBatonComponent> ent, ref StaminaMeleeHitEvent args)
    {
        foreach (var (uid, _) in args.HitList)
        {
            if (TryComp<LayingDownComponent>(uid, out var layingDownComponent))
            {
                _layingDown.TryLieDown(uid, layingDownComponent, null, DropHeldItemsBehavior.NoDrop);
            }
        }
    }

    private void OnStaminaHitAttempt(Entity<TelescopicBatonComponent> entity, ref StaminaDamageOnHitAttemptEvent args)
    {
        if (!_itemToggle.IsActivated(entity.Owner))
            args.Cancelled = true;
    }

    private void OnExamined(Entity<TelescopicBatonComponent> entity, ref ExaminedEvent args)
    {
        var onMsg = _itemToggle.IsActivated(entity.Owner)
            ? Loc.GetString("comp-telebaton-examined-on")
            : Loc.GetString("comp-telebaton-examined-off");
        args.PushMarkup(onMsg);
    }

    private void ToggleDone(Entity<TelescopicBatonComponent> entity, ref ItemToggledEvent args)
    {
        _item.SetHeldPrefix(entity.Owner, args.Activated ? "on" : "off");
    }
}
