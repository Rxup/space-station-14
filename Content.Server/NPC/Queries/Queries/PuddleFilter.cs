namespace Content.Server.NPC.Queries.Queries;

public sealed partial class PuddleFilter : UtilityQueryFilter
{
    // start-backmen: cleanbot-footprints
    /// <summary>
    /// Keep footprint stains in the query even when their solution is empty or fully evaporates,
    /// so cleaning bots can mop visible traces.
    /// </summary>
    [DataField("includeFootprints")]
    public bool IncludeFootprints;
    // end-backmen: cleanbot-footprints
}
