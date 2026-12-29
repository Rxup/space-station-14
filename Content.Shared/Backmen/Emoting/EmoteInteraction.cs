using Robust.Shared.Utility;

namespace Content.Shared.Backmen.Emoting;

/// <summary>
/// A context interaction shown in the emote wheel for the entity under the cursor.
/// </summary>
public sealed class EmoteInteraction
{
    public string Id = string.Empty;
    public string Name = string.Empty;
    public string? Description;
    public SpriteSpecifier? Icon;
    public EntityUid? IconEntity;
    public string? Group;
    public SpriteSpecifier? GroupIcon;
    public string? ParentGroup;
    public SpriteSpecifier? ParentGroupIcon;
    public int Priority;
    public bool Disabled;
    public Action? Act;
}

[ByRefEvent]
public struct GetEmoteInteractionsEvent
{
    public readonly EntityUid User;
    public readonly EntityUid Target;
    public readonly EntityUid? Used;
    public readonly bool HasHands;
    public readonly bool CanInteract;
    public readonly bool CanAccess;
    public readonly List<EmoteInteraction> Interactions;

    public GetEmoteInteractionsEvent(
        EntityUid user,
        EntityUid target,
        EntityUid? used,
        bool hasHands,
        bool canInteract,
        bool canAccess,
        List<EmoteInteraction>? interactions = null)
    {
        User = user;
        Target = target;
        Used = used;
        HasHands = hasHands;
        CanInteract = canInteract;
        CanAccess = canAccess;
        Interactions = interactions ?? new List<EmoteInteraction>();
    }

    public readonly bool Contains(string id)
    {
        foreach (var interaction in Interactions)
        {
            if (interaction.Id == id)
                return true;
        }

        return false;
    }
}
