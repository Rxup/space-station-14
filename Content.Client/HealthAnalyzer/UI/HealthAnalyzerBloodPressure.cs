// start-backmen: health-analyzer-blood-pressure
namespace Content.Client.HealthAnalyzer.UI;

/// <summary>
/// Formats the server-authoritative systemic arterial pressure.
/// </summary>
internal static class HealthAnalyzerBloodPressure
{
    public static string Format(float systolic, float diastolic)
    {
        return Loc.GetString("health-analyzer-window-entity-blood-pressure-inline",
            ("systolic", (int) MathF.Round(systolic, MidpointRounding.AwayFromZero)),
            ("diastolic", (int) MathF.Round(diastolic, MidpointRounding.AwayFromZero)));
    }
}
// end-backmen: health-analyzer-blood-pressure
