using Content.Shared.Body;
using Content.Shared.Construction;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Shared.Backmen.Surgery.Graph;

/// <summary>
/// Backmen adaptation of offmed's surgery graph OrganDamage condition.
/// Succeeds when the accumulated damage of the organ in <see cref="Category"/> is within
/// [<see cref="Min"/>, <see cref="Max"/>].
/// </summary>
[DataDefinition]
public sealed partial class OrganDamage : IGraphCondition
{
    /// <summary>
    /// Category of the organ to check (e.g. Heart, Lungs).
    /// </summary>
    [DataField(required: true)]
    public ProtoId<OrganCategoryPrototype> Category;

    /// <summary>
    /// Minimum accumulated damage (inclusive).
    /// </summary>
    [DataField]
    public FixedPoint2 Min = FixedPoint2.Zero;

    /// <summary>
    /// Maximum accumulated damage (inclusive).
    /// </summary>
    [DataField]
    public FixedPoint2 Max = FixedPoint2.MaxValue;

    // TODO: offmed's dedicated keys (construction-examine-<organ>-damage-range /
    // construction-step-<organ>-damage-range) are not present in this repository's locales.
    // Until they are added, use the neutral existing health-condition strings.
    private const string ExamineLocKey = "construction-examine-condition-low-health";
    private const string GuideLocKey = "construction-step-condition-low-health";

    public bool Condition(EntityUid uid, IEntityManager entityManager)
    {
        if (!entityManager.System<BodySystem>().TryGetOrganByCategory(uid, Category, out var organ))
            return false;

        return InRange(organ.Comp);
    }

    public bool DoExamine(ExaminedEvent args)
    {
        var entityManager = IoCManager.Resolve<IEntityManager>();
        if (!entityManager.System<BodySystem>().TryGetOrganByCategory(args.Examined, Category, out var organ))
            return false;

        if (InRange(organ.Comp))
            return false;

        args.PushMarkup(Loc.GetString(ExamineLocKey));
        return true;
    }

    public IEnumerable<ConstructionGuideEntry> GenerateGuideEntry()
    {
        yield return new ConstructionGuideEntry
        {
            Localization = GuideLocKey,
        };
    }

    /// <summary>
    /// OrganComponent.OrganIntegrity stores remaining organ HP: accumulated damage is
    /// <see cref="OrganComponent.IntegrityCap"/> minus <see cref="OrganComponent.OrganIntegrity"/>.
    /// </summary>
    private bool InRange(OrganComponent organ)
    {
        var damage = organ.IntegrityCap - organ.OrganIntegrity;
        return damage >= Min && damage <= Max;
    }
}
