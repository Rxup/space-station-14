using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery.Wounds.Systems;
using Content.Shared.Body.Part;
using Content.Shared.Construction;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;

namespace Content.Shared.Backmen.Surgery.Graph;

/// <summary>
/// Backmen adaptation of offmed's surgery graph AddWound action.
/// Induces a wound on the external organ (woundable) selected by body part.
/// </summary>
[DataDefinition]
public sealed partial class AddWound : IGraphAction
{
    /// <summary>
    /// Wound entity prototype ID, e.g. "Slash", "Blunt", "Piercing", "Heat".
    /// </summary>
    [DataField(required: true)]
    public string Wound = "Slash";

    /// <summary>
    /// Damage specifier whose total is used as the wound severity.
    /// WoundSystem takes only the total severity, not individual damage types.
    /// </summary>
    [DataField(required: true)]
    public DamageSpecifier Damages = new();

    /// <summary>
    /// External body part (woundable organ) to wound. Defaults to the chest.
    /// </summary>
    [DataField]
    public BodyPartType Part = BodyPartType.Chest;

    /// <summary>
    /// Laterality for paired parts (Arm, Hand, Leg, Foot). Ignored for unpaired parts.
    /// </summary>
    [DataField]
    public BodyPartSymmetry? Symmetry;

    public void PerformAction(EntityUid uid, EntityUid? userUid, IEntityManager entityManager)
    {
        if (Damages.Empty)
            return;

        var severity = Damages.GetTotal();
        if (severity <= FixedPoint2.Zero)
            return;

        var body = entityManager.System<BkmBodySharedSystem>();
        if (!body.TryGetWoundableTargetByType(uid, Part, Symmetry, out var woundable))
            return;

        // TryInduceWound is a virtual shared API; the server implementation continues an
        // existing wound of the same damage type or creates a new one and updates the
        // woundable integrity/severity, wound pain (PainInflicter) and body wound events.
        entityManager.System<WoundSystem>().TryInduceWound(woundable, Wound, severity, out _);
    }
}
