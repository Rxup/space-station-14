using System.Linq;
using Content.Shared.Backmen.Surgery.Traumas.Systems;
using Content.Shared.Body;
using Content.Shared.Construction;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Shared.Backmen.Surgery.Graph;

/// <summary>
/// Backmen adaptation of offmed's surgery graph ChangeOrganDamage action.
/// Adds (<see cref="Amount"/> &gt; 0) or heals (<see cref="Amount"/> &lt; 0) damage through
/// the shared TraumaSystem organ damage modifier API. The server TraumaSystem override does
/// the actual work; the shared virtual implementations are no-ops on the client.
/// </summary>
[DataDefinition]
public sealed partial class ChangeOrganDamage : IGraphAction
{
    /// <summary>
    /// Identifier used for the graph-owned damage modifier.
    /// </summary>
    public const string ModifierIdentifier = "SurgeryGraph";

    /// <summary>
    /// Category of the organ to change (e.g. Heart, Lungs).
    /// </summary>
    [DataField(required: true)]
    public ProtoId<OrganCategoryPrototype> Category;

    /// <summary>
    /// Damage to add. Negative values heal existing damage modifiers.
    /// </summary>
    [DataField(required: true)]
    public FixedPoint2 Amount;

    public void PerformAction(EntityUid uid, EntityUid? userUid, IEntityManager entityManager)
    {
        if (Amount == FixedPoint2.Zero)
            return;

        if (!entityManager.System<BodySystem>().TryGetOrganByCategory(uid, Category, out var organ))
            return;

        var trauma = entityManager.System<TraumaSystem>();

        if (Amount > FixedPoint2.Zero)
        {
            // Attach the modifier to the organ itself, like other Backmen organ effects do.
            // Stack into the graph-owned modifier if it already exists.
            if (!trauma.TryChangeOrganDamageModifier(organ.Owner, Amount, organ.Owner, ModifierIdentifier, organ.Comp))
                trauma.TryAddOrganDamageModifier(organ.Owner, Amount, organ.Owner, ModifierIdentifier, organ.Comp);

            return;
        }

        HealOrgan(trauma, organ, -Amount);
    }

    /// <summary>
    /// Reduces positive (damage) modifiers on the organ, removing them when fully healed.
    /// Negative (healing) modifiers belong to other effects and are left alone.
    /// </summary>
    private static void HealOrgan(TraumaSystem trauma, Entity<OrganComponent> organ, FixedPoint2 healAmount)
    {
        foreach (var modifier in organ.Comp.IntegrityModifiers.ToArray())
        {
            if (healAmount <= FixedPoint2.Zero)
                break;

            if (modifier.Value <= FixedPoint2.Zero)
                continue;

            if (modifier.Value <= healAmount)
            {
                healAmount -= modifier.Value;
                trauma.TryRemoveOrganDamageModifier(organ.Owner, modifier.Key.Item2, modifier.Key.Item1, organ.Comp);
            }
            else
            {
                trauma.TryChangeOrganDamageModifier(organ.Owner, -healAmount, modifier.Key.Item2, modifier.Key.Item1, organ.Comp);
                break;
            }
        }
    }
}
