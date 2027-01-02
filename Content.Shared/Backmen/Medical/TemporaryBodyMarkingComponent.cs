using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Shared.Backmen.Medical;

/// <summary>
/// Marks organ markings that are temporary visual effects rather than part of
/// the character's permanent appearance. Such markings must not be copied to
/// clones or stored in appearance snapshots.
/// </summary>
[RegisterComponent]
public sealed partial class TemporaryBodyMarkingComponent : Component
{
    public List<TemporaryBodyMarking> Markings = new();

    public bool IsTemporary(HumanoidVisualLayers layer, ProtoId<MarkingPrototype> markingId)
    {
        foreach (var marking in Markings)
        {
            if (marking.Layer == layer && marking.MarkingId == markingId)
                return true;
        }

        return false;
    }
}

public readonly record struct TemporaryBodyMarking(
    HumanoidVisualLayers Layer,
    ProtoId<MarkingPrototype> MarkingId);
