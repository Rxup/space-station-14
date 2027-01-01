using System.Numerics;
using Content.Shared.MedicalScanner;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.Backmen.Medical.UI;

/// <summary>
/// An animated arterial pulse waveform (sphygmogram) used by the health analyzer
/// instead of a plain progress bar for the total nerve-system pain value.
/// </summary>
public sealed partial class PainPulseControl : Control
{
    private const float BaselineFraction = 0.82f;
    private const float AmplitudeFraction = 0.7f;
    private const float RestingPulse = 70f;
    private const float PulsePerPain = 0.85f;
    private const float MaxPulse = 180f;

    [Dependency] private IGameTiming _timing = default!;

    private double _time;
    private float _pain;
    private float _maxPain = HealthAnalyzerPainScale.DefaultMaxPain;
    private Color _color = Color.FromHex("#39E65A");
    private bool _dead;
    private int? _pulseOverride;

    public PainPulseControl()
    {
        IoCManager.InjectDependencies(this);
        MinSize = new Vector2(0f, 42f);
        HorizontalExpand = true;
        Margin = new Thickness(0, 2, 0, 0);
        MouseFilter = MouseFilterMode.Ignore;
    }

    public void SetPain(float pain, float maxPain, Color color, bool dead = false, int? pulseRate = null)
    {
        _pain = Math.Max(0f, pain);
        _maxPain = Math.Max(1f, maxPain);
        _color = color;
        _dead = dead;
        _pulseOverride = pulseRate;
        _time = _timing.CurTime.TotalSeconds;
    }

    /// <summary>
    /// Resting adult pulse is 70 bpm. Pain raises it linearly up to 180 bpm.
    /// </summary>
    public static int GetPulse(float pain, bool dead = false)
    {
        if (dead)
            return 0;

        var bpm = RestingPulse + Math.Max(0f, pain) * PulsePerPain;
        return (int) MathF.Round(Math.Clamp(bpm, RestingPulse, MaxPulse));
    }

    private int GetCurrentPulse()
    {
        if (_dead)
            return 0;

        return _pulseOverride ?? GetPulse(_pain, _dead);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (Visible)
            _time = _timing.CurTime.TotalSeconds;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var width = (float) PixelWidth;
        var height = (float) PixelHeight;
        if (width <= 2f || height <= 2f)
            return;

        var background = Color.FromHex("#101117");
        var border = Color.FromHex("#363A45");
        var grid = new Color(1f, 1f, 1f, 0.07f);
        var area = new Color(_color.R, _color.G, _color.B, 0.12f);
        var glow = new Color(_color.R, _color.G, _color.B, 0.28f);

        handle.DrawRect(new UIBox2(0f, 0f, width, height), background);

        for (var i = 1; i <= 3; i++)
        {
            var y = height * i / 4f;
            handle.DrawLine(new Vector2(0f, y), new Vector2(width, y), grid);
        }

        var pulse = GetCurrentPulse();
        var stage = HealthAnalyzerPainScale.GetStage(_pain);
        var amplitudeScale = _dead || pulse <= 0 ? 0f : stage switch
        {
            HealthAnalyzerPainStage.Pain => 0.48f,
            HealthAnalyzerPainStage.Agony => 0.68f,
            HealthAnalyzerPainStage.PainShock => 0.84f,
            HealthAnalyzerPainStage.Extreme => 1f,
            _ => 0.28f,
        };

        var baselineY = height * BaselineFraction;
        var amplitude = height * AmplitudeFraction * amplitudeScale;
        var beatsPerSecond = pulse / 60.0;
        var visibleBeats = MathF.Max(2.5f, width / 85f);

        var actualWidth = width;
        var step = MathF.Max(2f, actualWidth / 180f);
        var sampleCount = (int) MathF.Ceiling(actualWidth / step);

        Vector2? previous = null;
        for (var i = 0; i <= sampleCount; i++)
        {
            var x = MathF.Min(actualWidth, i * step);
            var phase = _time * beatsPerSecond + x / actualWidth * visibleBeats;
            phase -= Math.Floor(phase);
            var y = baselineY - PulseShape((float) phase) * amplitude;
            var point = new Vector2(x, y);

            if (y < baselineY - 0.5f)
                handle.DrawRect(new UIBox2(x, y, MathF.Min(actualWidth, x + step), baselineY), area);

            if (previous is { } prev)
            {
                handle.DrawLine(prev + new Vector2(0f, -1f), point + new Vector2(0f, -1f), glow);
                handle.DrawLine(prev + new Vector2(0f, 1f), point + new Vector2(0f, 1f), glow);
                handle.DrawLine(prev, point, _color);
            }

            previous = point;
        }

        // A bright dot follows the newest end of the waveform.
        var lastX = actualWidth - MathF.Min(4f, actualWidth / 8f);
        var lastPhase = _time * beatsPerSecond + lastX / actualWidth * visibleBeats;
        lastPhase -= Math.Floor(lastPhase);
        var lastY = baselineY - PulseShape((float) lastPhase) * amplitude;
        handle.DrawCircle(new Vector2(lastX, lastY), 5f, new Color(_color.R, _color.G, _color.B, 0.16f));
        handle.DrawCircle(new Vector2(lastX, lastY), 2f, _color);

        handle.DrawRect(new UIBox2(0f, 0f, width, height), border, false);
    }

    private static float PulseShape(float phase)
    {
        // Systolic upstroke, slow pressure fall, dicrotic notch and the
        // diastolic tail make this an arterial pulse wave instead of an ECG.
        if (phase < 0.12f)
            return 0f;

        if (phase < 0.22f)
            return SmoothStep((phase - 0.12f) / 0.1f);

        if (phase < 0.36f)
            return Lerp(1f, 0.52f, SmoothStep((phase - 0.22f) / 0.14f));

        if (phase < 0.47f)
        {
            var t = (phase - 0.36f) / 0.11f;
            return 0.52f + 0.14f * MathF.Sin(t * MathF.PI);
        }

        if (phase < 0.96f)
            return Lerp(0.52f, 0f, SmoothStep((phase - 0.47f) / 0.49f));

        return 0f;
    }

    private static float SmoothStep(float value)
    {
        value = Math.Clamp(value, 0f, 1f);
        return value * value * (3f - 2f * value);
    }

    private static float Lerp(float from, float to, float value)
    {
        return from + (to - from) * value;
    }
}
