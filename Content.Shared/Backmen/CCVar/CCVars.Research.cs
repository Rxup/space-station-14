using Robust.Shared.Configuration;

namespace Content.Shared.Backmen.CCVar;

public sealed partial class CCVars
{
    /// <summary>
    ///     Multiplier for positive R&amp;D point gains from all sources except research disks.
    ///     Spending points and negative deltas are not affected.
    /// </summary>
    public static readonly CVarDef<float> ResearchPointsMultiplier =
        CVarDef.Create("research.points_multiplier", 0.4f, CVar.SERVERONLY);
}
