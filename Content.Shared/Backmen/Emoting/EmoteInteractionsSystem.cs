using Content.Shared.ActionBlocker;
using Content.Shared.Ghost;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Serialization;

namespace Content.Shared.Backmen.Emoting;

/// <summary>
/// Collects contextual interactions for the emote wheel and relays the chosen one to the server.
/// </summary>
public sealed partial class EmoteInteractionsSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private EntityQuery<GhostComponent> _ghostQuery = default!;
    [Dependency] private EntityQuery<HandsComponent> _handsQuery = default!;

    private readonly List<EmoteInteraction> _requestBuffer = new();

    public override void Initialize()
    {
        base.Initialize();

        if (_net.IsServer)
            SubscribeNetworkEvent<RequestEmoteInteractionEvent>(OnRequest);
    }

    public List<EmoteInteraction> GetInteractions(EntityUid user, EntityUid target, List<EmoteInteraction>? buffer = null)
    {
        var interactions = buffer ?? new List<EmoteInteraction>();
        interactions.Clear();

        if (TerminatingOrDeleted(user) || TerminatingOrDeleted(target) || _ghostQuery.HasComp(user))
            return interactions;

        _interaction.TryGetUsedEntity(user, out var used);
        var ev = new GetEmoteInteractionsEvent(
            user,
            target,
            used,
            _handsQuery.HasComp(user),
            _actionBlocker.CanInteract(user, target),
            _interaction.InRangeAndAccessible(user, target),
            interactions);
        RaiseLocalEvent(target, ref ev, true);

        ev.Interactions.Sort(static (a, b) => a.Priority != b.Priority
            ? b.Priority.CompareTo(a.Priority)
            : string.Compare(a.Name, b.Name, StringComparison.CurrentCulture));
        return ev.Interactions;
    }

    public void RequestInteraction(EntityUid target, string id)
    {
        RaisePredictiveEvent(new RequestEmoteInteractionEvent(GetNetEntity(target), id));
    }

    private void OnRequest(RequestEmoteInteractionEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user || !TryGetEntity(msg.Target, out var target))
            return;

        foreach (var interaction in GetInteractions(user, target.Value, _requestBuffer))
        {
            if (interaction.Id != msg.Id)
                continue;

            if (!interaction.Disabled)
                interaction.Act?.Invoke();
            return;
        }
    }
}

[Serializable, NetSerializable]
public sealed class RequestEmoteInteractionEvent(NetEntity target, string id) : EntityEventArgs
{
    public readonly NetEntity Target = target;
    public readonly string Id = id;
}
