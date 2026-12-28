using Content.Server.Chat.Systems;
using Content.Server.Emoting.Components;
using Content.Shared.Chat;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Hands.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.Emoting.Systems;

public sealed partial class BodyEmotesSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ChatSystem _chat = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BodyEmotesComponent, EmoteEvent>(OnEmote);
    }

    private void OnEmote(EntityUid uid, BodyEmotesComponent component, ref EmoteEvent args)
    {
        if (args.Handled)
            return;

        var cat = args.Emote.Category;
        // start-backmen: emote-categories
        if (cat == EmoteCategory.Hands)
        {
            args.Handled = TryEmoteHands(uid, args.Emote, component);
        }
        else if (cat is EmoteCategory.General or EmoteCategory.Face or EmoteCategory.Body)
        {
            args.Handled = TryPlayBodySound(uid, component, args.Emote);
        }
        // end-backmen: emote-categories
    }

    private bool TryEmoteHands(EntityUid uid, EmotePrototype emote, BodyEmotesComponent component)
    {
        // check that user actually has hands to do emote sound
        if (!TryComp(uid, out HandsComponent? hands) || hands.Count <= 0)
            return false;

        if (!_proto.Resolve(component.SoundsId, out var sounds))
            return false;

        // start-backmen: emote-categories
        return TryPlayBodySound(uid, component, emote);
        // end-backmen: emote-categories
    }
}
