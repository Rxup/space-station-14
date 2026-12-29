using Content.Shared.ActionBlocker;
using Content.Shared.Alert;
using Content.Shared.Backmen.Emoting;
using Content.Shared.Chat;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared.Backmen.Emoting.Duo;

public sealed partial class DuoEmoteSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedChatSystem _chat = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private EntityQuery<DuoEmoteOfferingComponent> _offeringQuery = default!;
    [Dependency] private EntityQuery<HandsComponent> _handsQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<VirtualItemComponent> _virtualItemQuery = default!;

    private static readonly SpriteSpecifier GroupIcon =
        new SpriteSpecifier.Rsi(new ResPath("/Textures/_Goobstation/Interface/Emotes/emote_menu.rsi"), "duo");

    private const float BreakRangeBonus = 1f;

    private readonly List<Entity<DuoEmoteOfferingComponent>> _toUpdate = new();

    [SubscribeLocalEvent]
    private void OnGetInteractions(Entity<MobStateComponent> ent, ref GetEmoteInteractionsEvent args)
    {
        var user = args.User;
        var target = ent.Owner;
        if (user == target
            || !args.CanInteract
            || !args.CanAccess
            || !_mobStateQuery.HasComp(user))
            return;

        if (_offeringQuery.TryComp(target, out var incoming)
            && incoming.Target == user
            && _proto.Resolve(incoming.Emote, out var incomingProto))
        {
            AddAcceptInteractions(user, target, incomingProto, args);
        }

        foreach (var proto in _proto.EnumeratePrototypes<DuoEmotePrototype>())
        {
            if (incoming?.Target == user && incoming.Emote == proto.ID)
                continue;

            AddOfferInteractions(user, target, proto, args);
        }
    }

    private void AddAcceptInteractions(EntityUid user, EntityUid offerer, DuoEmotePrototype proto, GetEmoteInteractionsEvent args)
    {
        EntityUid? item = null;
        if (_offeringQuery.TryComp(offerer, out var offering))
            item = offering.Item;

        var acceptArgs = new List<(string, object)>
        {
            ("target", Identity.Entity(offerer, EntityManager)),
        };
        if (item is { } acceptedItem)
            acceptArgs.Add(("item", acceptedItem));
        var name = Loc.GetString(proto.AcceptName, acceptArgs.ToArray());
        if (proto.Choices.Count == 0)
        {
            args.Interactions.Add(new EmoteInteraction
            {
                Id = $"duo-accept:{proto.ID}",
                Name = name,
                Icon = proto.Icon,
                IconEntity = item,
                Priority = 100,
                Act = () => TryAccept(user, offerer, null),
            });
            return;
        }

        foreach (var choice in proto.Choices)
        {
            var choiceId = choice.Id;
            args.Interactions.Add(new EmoteInteraction
            {
                Id = $"duo-accept:{proto.ID}:{choice.Id}",
                Name = Loc.GetString(choice.Name),
                Icon = choice.Icon,
                Group = name,
                GroupIcon = proto.Icon,
                Priority = 100,
                Act = () => TryAccept(user, offerer, choiceId),
            });
        }
    }

    private void AddOfferInteractions(EntityUid user, EntityUid target, DuoEmotePrototype proto, GetEmoteInteractionsEvent args)
    {
        if (!_mobState.IsAlive(target) || !CanParticipate(user, proto, !proto.GiveItem))
            return;

        if ((proto.FreeHands > 0 || proto.GiveItem) && !_handsQuery.HasComp(target))
            return;

        EntityUid? item = null;
        if (proto.GiveItem && (item = GetOfferableItem(user)) == null)
            return;

        var protoId = proto.ID;
        var name = item is { } offeredItem
            ? Loc.GetString(proto.Name, ("item", offeredItem))
            : Loc.GetString(proto.Name);
        if (proto.Choices.Count == 0)
        {
            args.Interactions.Add(new EmoteInteraction
            {
                Id = $"duo:{proto.ID}",
                Name = name,
                Icon = proto.Icon,
                IconEntity = item,
                Group = proto.Grouped ? Loc.GetString("duo-emote-group") : null,
                GroupIcon = proto.Grouped ? GroupIcon : null,
                Priority = proto.Priority,
                Act = () => TryOffer(user, target, protoId, null),
            });
            return;
        }

        foreach (var choice in proto.Choices)
        {
            var choiceId = choice.Id;
            args.Interactions.Add(new EmoteInteraction
            {
                Id = $"duo:{proto.ID}:{choice.Id}",
                Name = Loc.GetString(choice.Name),
                Icon = choice.Icon,
                Group = name,
                GroupIcon = proto.Icon,
                ParentGroup = proto.Grouped ? Loc.GetString("duo-emote-group") : null,
                ParentGroupIcon = proto.Grouped ? GroupIcon : null,
                Priority = proto.Priority,
                Act = () => TryOffer(user, target, protoId, choiceId),
            });
        }
    }

    private bool CanParticipate(EntityUid uid, DuoEmotePrototype proto, bool checkHands = true)
    {
        return _mobState.IsAlive(uid)
               && _actionBlocker.CanInteract(uid, null)
               && (!checkHands || proto.FreeHands <= 0 || _hands.CountFreeHands(uid) >= proto.FreeHands);
    }

    private EntityUid? GetOfferableItem(EntityUid uid)
    {
        if (_hands.GetActiveItem(uid) is not { } item
            || _virtualItemQuery.HasComp(item)
            || !_hands.CanDrop(uid, item))
            return null;

        return item;
    }

    private bool InRange(EntityUid a, EntityUid b, float range)
    {
        return _interaction.InRangeAndAccessible(a, b, range);
    }

    public bool TryOffer(Entity<MobStateComponent?> user, Entity<MobStateComponent?> target, ProtoId<DuoEmotePrototype> emote, string? choice)
    {
        if (_net.IsClient || user.Owner == target.Owner || !_proto.Resolve(emote, out var proto))
            return false;

        if (!_mobStateQuery.Resolve(user, ref user.Comp, logMissing: false)
            || !_mobStateQuery.Resolve(target, ref target.Comp, logMissing: false))
            return false;

        if (_offeringQuery.TryComp(target.Owner, out var incoming) && incoming.Target == user.Owner && incoming.Emote == emote)
            return TryAccept(user.Owner, target.Owner, choice);

        if (!CanParticipate(user.Owner, proto, !proto.GiveItem) || !_mobState.IsAlive(target.Owner))
            return false;

        EntityUid? item = null;
        if (proto.GiveItem && (item = GetOfferableItem(user.Owner)) == null)
            return false;

        if (!InRange(user.Owner, target.Owner, proto.Range))
        {
            _popup.PopupEntity(Loc.GetString("duo-emote-too-far", ("target", Identity.Entity(target.Owner, EntityManager))), user.Owner, user.Owner);
            return false;
        }

        if (proto.Choices.Count > 0 && proto.Choices.Find(c => c.Id == choice) == null)
            return false;

        if (_offeringQuery.HasComp(user.Owner))
            EndOffer(user.Owner);

        var offering = EnsureComp<DuoEmoteOfferingComponent>(user.Owner);
        offering.Target = target.Owner;
        offering.Emote = emote;
        offering.Choice = choice;
        offering.Item = item;
        offering.ExpiresAt = _timing.CurTime + proto.Timeout;
        Dirty(user.Owner, offering);

        var countdown = (_timing.CurTime, offering.ExpiresAt);
        _alerts.ShowAlert(user.Owner, offering.OfferingAlert, cooldown: countdown);
        _alerts.ShowAlert(target.Owner, proto.Alert, cooldown: countdown);

        SendEmote(user.Owner, target.Owner, proto.OfferMessage, item);
        var popupArgs = new List<(string, object)>
        {
            ("target", Identity.Entity(user.Owner, EntityManager)),
        };
        if (item is { } popupItem)
            popupArgs.Add(("item", popupItem));
        _popup.PopupEntity(Loc.GetString(proto.OfferPopup, popupArgs.ToArray()),
            target.Owner,
            target.Owner,
            PopupType.Medium);
        return true;
    }

    public bool TryAccept(Entity<MobStateComponent?> accepter, Entity<DuoEmoteOfferingComponent?> offerer, string? choice)
    {
        if (_net.IsClient
            || !_offeringQuery.Resolve(offerer, ref offerer.Comp, logMissing: false)
            || offerer.Comp!.Target != accepter.Owner
            || !_mobStateQuery.Resolve(accepter, ref accepter.Comp, logMissing: false)
            || !_proto.Resolve(offerer.Comp.Emote, out var proto))
            return false;

        var offering = offerer.Comp;
        if (_timing.CurTime >= offering.ExpiresAt)
        {
            Expire(offerer.Owner, offering);
            return false;
        }

        if (!CanParticipate(offerer.Owner, proto, !proto.GiveItem) || !CanParticipate(accepter.Owner, proto))
        {
            _popup.PopupEntity(Loc.GetString("duo-emote-cannot"), accepter.Owner, accepter.Owner);
            return false;
        }

        if (!InRange(accepter.Owner, offerer.Owner, proto.Range))
        {
            _popup.PopupEntity(Loc.GetString("duo-emote-too-far", ("target", Identity.Entity(offerer.Owner, EntityManager))), accepter.Owner, accepter.Owner);
            return false;
        }

        var offeredItem = offering.Item;
        if (proto.GiveItem && (offeredItem is not { } given || !_hands.IsHolding(offerer.Owner, given)))
        {
            EndOffer(offerer.Owner);
            return false;
        }

        var offererChoice = offering.Choice;
        EndOffer(offerer.Owner);
        return Complete(proto, offerer.Owner, accepter.Owner, offererChoice, choice, offeredItem);
    }

    private bool Complete(DuoEmotePrototype proto,
        EntityUid offerer,
        EntityUid accepter,
        string? offererChoice,
        string? accepterChoice,
        EntityUid? item)
    {
        if (proto.GiveItem && item is { } given && !TryGiveItem(offerer, accepter, given))
            return false;

        if (proto.Choices.Count > 0)
        {
            var mine = proto.Choices.Find(c => c.Id == offererChoice) ?? _random.Pick(proto.Choices);
            var theirs = proto.Choices.Find(c => c.Id == accepterChoice) ?? _random.Pick(proto.Choices);

            SendEmote(offerer, accepter, mine.Message);
            SendEmote(accepter, offerer, theirs.Message);
        }
        else
        {
            var message = proto.AcceptMessage;
            if (proto.AllHandsMessage != null
                && _hands.CountFreeHands(offerer) >= proto.AllHandsFreeHands
                && _hands.CountFreeHands(accepter) >= proto.AllHandsFreeHands)
                message = proto.AllHandsMessage;

            if (message is { } accept)
                SendEmote(accepter, offerer, accept, item);
        }

        if (proto.Sound != null)
            _audio.PlayPvs(proto.Sound, accepter);

        _interaction.DoContactInteraction(offerer, accepter);
        return true;
    }

    private bool TryGiveItem(EntityUid offerer, EntityUid accepter, EntityUid item)
    {
        if (!_hands.TryDrop(offerer, item, checkActionBlocker: false))
            return false;

        if (_hands.TryPickupAnyHand(accepter, item))
            return true;

        _hands.TryPickupAnyHand(offerer, item, checkActionBlocker: false);
        _popup.PopupEntity(Loc.GetString("duo-emote-cannot"), accepter, accepter);
        return false;
    }

    public void Retract(Entity<DuoEmoteOfferingComponent?> offerer)
    {
        if (_net.IsClient
            || !_offeringQuery.Resolve(offerer, ref offerer.Comp, logMissing: false)
            || !_proto.Resolve(offerer.Comp!.Emote, out var proto))
            return;

        var target = offerer.Comp.Target;
        var item = offerer.Comp.Item;
        EndOffer(offerer.Owner);

        if (proto.RetractMessage is { } retract && Exists(target))
            SendEmote(offerer.Owner, target, retract, item);
    }

    private void Expire(EntityUid offerer, DuoEmoteOfferingComponent offering)
    {
        var target = offering.Target;
        var item = offering.Item;
        var message = _proto.Resolve(offering.Emote, out var proto) ? proto.ExpireMessage : null;
        EndOffer(offerer);

        if (message is { } expire && Exists(target))
            SendEmote(offerer, target, expire, item);
    }

    private void EndOffer(EntityUid offerer)
    {
        if (!_offeringQuery.TryComp(offerer, out var offering))
            return;

        var target = offering.Target;
        var emote = offering.Emote;
        _alerts.ClearAlert(offerer, offering.OfferingAlert);
        RemComp<DuoEmoteOfferingComponent>(offerer);

        if (!Exists(target) || !_proto.Resolve(emote, out var proto))
            return;

        RefreshTargetAlert(target, proto);
    }

    private void RefreshTargetAlert(EntityUid target, DuoEmotePrototype endedProto, EntityUid? ignoreOfferer = null)
    {
        var endedKey = _proto.Index(endedProto.Alert).AlertKey;
        EntityUid? nextOfferer = null;
        TimeSpan nextExpiry = default;
        DuoEmotePrototype? nextProto = null;

        var query = EntityQueryEnumerator<DuoEmoteOfferingComponent>();
        while (query.MoveNext(out var offerer, out var other))
        {
            if (offerer == ignoreOfferer || other.Target != target || !_proto.Resolve(other.Emote, out var otherProto))
                continue;

            if (!_proto.Index(otherProto.Alert).AlertKey.Equals(endedKey))
                continue;

            if (nextOfferer == null || other.ExpiresAt > nextExpiry)
            {
                nextOfferer = offerer;
                nextExpiry = other.ExpiresAt;
                nextProto = otherProto;
            }
        }

        if (nextOfferer != null && nextProto != null)
            _alerts.ShowAlert(target, nextProto.Alert, cooldown: (_timing.CurTime, nextExpiry));
        else
            _alerts.ClearAlert(target, endedProto.Alert);
    }

    private void SendEmote(EntityUid source, EntityUid target, LocId message, EntityUid? item = null)
    {
        var args = new List<(string, object)>
        {
            ("user", Identity.Entity(source, EntityManager)),
            ("target", Identity.Entity(target, EntityManager)),
        };
        if (item is { } givenItem)
            args.Add(("item", givenItem));

        _chat.TrySendInGameICMessage(source,
            Loc.GetString(message, args.ToArray()),
            InGameICChatType.Emote,
            ChatTransmitRange.Normal,
            ignoreActionBlocker: true);
    }

    [SubscribeLocalEvent]
    private void OnAcceptAlert(Entity<AlertsComponent> ent, ref AcceptDuoEmoteAlertEvent args)
    {
        if (args.Handled || _net.IsClient)
            return;

        EntityUid? best = null;
        var bestDistance = float.MaxValue;
        var ourPos = Transform(ent).Coordinates;
        var hasChoiceOffer = false;
        var query = EntityQueryEnumerator<DuoEmoteOfferingComponent, TransformComponent>();
        while (query.MoveNext(out var offerer, out var offering, out var xform))
        {
            if (offering.Target != ent.Owner
                || _timing.CurTime >= offering.ExpiresAt
                || !_proto.Resolve(offering.Emote, out var proto)
                || proto.Alert != args.AlertId)
                continue;

            if (proto.Choices.Count > 0)
            {
                hasChoiceOffer = true;
                continue;
            }

            if (!CanParticipate(offerer, proto, !proto.GiveItem)
                || !InRange(ent.Owner, offerer, proto.Range)
                || !xform.Coordinates.TryDistance(EntityManager, ourPos, out var distance)
                || distance >= bestDistance)
                continue;

            best = offerer;
            bestDistance = distance;
        }

        if (best is not { } found)
        {
            if (hasChoiceOffer)
                _popup.PopupEntity(Loc.GetString("duo-emote-choice-use-interactions"), ent.Owner, ent.Owner);

            if (!HasActiveOfferForAlert(ent.Owner, args.AlertId))
                _alerts.ClearAlert(ent.Owner, args.AlertId);
            return;
        }

        args.Handled = true;
        TryAccept(ent.Owner, found, null);
    }

    private bool HasActiveOfferForAlert(EntityUid target, ProtoId<AlertPrototype> alert)
    {
        var key = _proto.Index(alert).AlertKey;
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<DuoEmoteOfferingComponent>();
        while (query.MoveNext(out _, out var offering))
        {
            if (offering.Target != target || now >= offering.ExpiresAt)
                continue;

            if (_proto.Resolve(offering.Emote, out var proto) &&
                _proto.Index(proto.Alert).AlertKey.Equals(key))
                return true;
        }

        return false;
    }

    [SubscribeLocalEvent]
    private void OnRetractAlert(Entity<DuoEmoteOfferingComponent> ent, ref RetractDuoEmoteAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        Retract(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnOffererShutdown(Entity<DuoEmoteOfferingComponent> ent, ref ComponentShutdown args)
    {
        if (_net.IsClient)
            return;

        var target = ent.Comp.Target;
        var emote = ent.Comp.Emote;
        var offeringAlert = ent.Comp.OfferingAlert;

        if (!TerminatingOrDeleted(ent))
            _alerts.ClearAlert(ent.Owner, offeringAlert);

        if (Exists(target) && _proto.Resolve(emote, out var proto))
            RefreshTargetAlert(target, proto, ent.Owner);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_net.IsClient)
            return;

        var now = _timing.CurTime;
        _toUpdate.Clear();
        var query = EntityQueryEnumerator<DuoEmoteOfferingComponent>();
        while (query.MoveNext(out var uid, out var offering))
            _toUpdate.Add((uid, offering));

        foreach (var (uid, offering) in _toUpdate)
        {
            if (TerminatingOrDeleted(offering.Target)
                || !_proto.Resolve(offering.Emote, out var proto)
                || !_mobState.IsAlive(uid)
                || !_mobState.IsAlive(offering.Target)
                || proto.GiveItem && !_hands.IsHolding(uid, offering.Item))
            {
                EndOffer(uid);
                continue;
            }

            if (now >= offering.ExpiresAt)
            {
                Expire(uid, offering);
                continue;
            }

            if (!InRange(uid, offering.Target, proto.Range + BreakRangeBonus))
            {
                _popup.PopupEntity(Loc.GetString("duo-emote-out-of-range"), uid, uid);
                EndOffer(uid);
            }
        }
    }
}
