// start-backmen: health-analyzer-blood-pressure
namespace Content.Client.HealthAnalyzer.UI;

/// <summary>
/// Presents a blood level as a tonometer-style reading. A full blood level is
/// defined as 120/80 mmHg and lower blood levels scale both readings linearly.
/// </summary>
internal static class HealthAnalyzerBloodPressure
{
    private const float ReferenceSystolic = 120f;
    private const float ReferenceDiastolic = 80f;

    public static string Format(float bloodLevel)
    {
        var (systolic, diastolic) = GetValues(bloodLevel);

        return Loc.GetString("health-analyzer-window-entity-blood-pressure-inline",
            ("systolic", systolic), ("diastolic", diastolic));
    }

    public static (int Systolic, int Diastolic) GetValues(float bloodLevel)
    {
        var level = Math.Clamp(bloodLevel, 0f, 1f);
        var systolic = (int) MathF.Round(level * ReferenceSystolic, MidpointRounding.AwayFromZero);
        var diastolic = (int) MathF.Round(level * ReferenceDiastolic, MidpointRounding.AwayFromZero);
        return (systolic, diastolic);
    }
}
// end-backmen: health-analyzer-blood-pressure
