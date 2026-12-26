using Content.Server.NPC.Queries.Considerations;
using Content.Server.NPC.Queries.Queries;
using Robust.Shared.Prototypes;

namespace Content.Server.NPC.Queries;

/// <summary>
/// Stores data for generic queries.
/// Each query is run in turn to get the final available results.
/// These results are then run through the considerations.
/// </summary>
[Prototype]
public sealed partial class UtilityQueryPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [ViewVariables(VVAccess.ReadWrite), DataField("query")]
    public List<UtilityQuery> Query = new();

    [ViewVariables(VVAccess.ReadWrite), DataField("considerations")]
    public List<UtilityConsideration> Considerations = new();

    // start-backmen: softcrit-target-priority
    /// <summary>
    ///     If true, alive targets take priority over soft-critical targets.
    ///     Soft-critical targets are used only when no alive target is available.
    /// </summary>
    [DataField("preferAliveTargets")]
    public bool PreferAliveTargets;
    // end-backmen: softcrit-target-priority

    /// <summary>
    /// How many entities we are allowed to consider. This is applied after all queries have run.
    /// </summary>
    [DataField("limit")]
    public int Limit = 128;
}
