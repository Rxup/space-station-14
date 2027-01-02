using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Server.Backmen.Medical;

/// <summary>
/// Temporary visual dressing applied to a body part.
/// </summary>
[RegisterComponent]
public sealed partial class ActiveBandageComponent : Component
{
    public ProtoId<MarkingPrototype> MarkingId;
    public HumanoidVisualLayers Layer;
    public TimeSpan ExpiresAt;

    /// <summary>
    /// Whether the marking was added by the bandage system. Markings that were
    /// already selected by the player must be left in place on expiry.
    /// </summary>
    public bool OwnsMarking;
}
