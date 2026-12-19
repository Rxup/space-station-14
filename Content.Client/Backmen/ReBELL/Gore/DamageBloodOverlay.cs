using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.Backmen.ReBELL.Gore;

/// <summary>
///     ReBELL 2: экранные брызги крови при получении физического урона.
///     Всплески плавно проявляются, держатся и плавно исчезают, как в референсе.
/// </summary>
public sealed partial class DamageBloodOverlay : Overlay
{
    [Dependency] private IResourceCache _cache = default!;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    private const int SplatStates = 6;
    private static readonly Color DefaultBloodColor = Color.FromHex("#8A0303");
    private static readonly TimeSpan TotalFlashTime = TimeSpan.FromSeconds(0.6);

    private readonly Texture[] _textures;
    private readonly List<Splash> _splashes = new();

    private float _flash;
    private Color _flashColor = DefaultBloodColor;

    public DamageBloodOverlay()
    {
        IoCManager.InjectDependencies(this);

        var rsi = _cache.GetResource<RSIResource>("/Textures/Fluids/splatter.rsi").RSI;
        _textures = new Texture[SplatStates];
        for (var i = 0; i < SplatStates; i++)
            _textures[i] = rsi[$"splatter-{i}"].GetFrames(RsiDirection.South)[0];

        ZIndex = 50;
    }

    /// <summary>
    ///     Добавляет всплеск(и) крови. <paramref name="strength"/> — 0..1.5, масштабирует количество и размер.
    /// </summary>
    public void AddHit(float strength, Color bloodColor)
    {
        if (strength <= 0f)
            return;

        _flash = MathF.Max(_flash, 0.12f + 0.22f * MathF.Min(strength, 1f));
        _flashColor = bloodColor;

        var count = 1 + (int) MathF.Round(strength * 3f);
        for (var i = 0; i < count; i++)
        {
            var angle = Random.Shared.NextSingle() * MathF.Tau;
            var radius = 0.15f + Random.Shared.NextSingle() * 0.45f;

            var splash = new Splash
            {
                Texture = _textures[Random.Shared.Next(_textures.Length)],
                Position = new Vector2(
                    Math.Clamp(0.5f + MathF.Cos(angle) * radius * 1.35f, -0.1f, 1.1f),
                    Math.Clamp(0.5f + MathF.Sin(angle) * radius, -0.1f, 1.1f)),
                Size = new Vector2(
                    0.16f + Random.Shared.NextSingle() * 0.34f,
                    0.14f + Random.Shared.NextSingle() * 0.32f),
                Age = -i * 0.1f,
                FadeIn = 0.22f + Random.Shared.NextSingle() * 0.16f,
                Hold = 0.55f + Random.Shared.NextSingle() * 0.75f,
                FadeOut = 0.9f + Random.Shared.NextSingle() * 0.7f,
                MaxAlpha = Math.Clamp(0.35f + 0.35f * strength, 0.3f, 0.85f),
                Color = bloodColor,
            };

            _splashes.Add(splash);
        }
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        var dt = args.DeltaSeconds;
        _flash = MathF.Max(0f, _flash - dt * 1.6f);

        for (var i = _splashes.Count - 1; i >= 0; i--)
        {
            var splash = _splashes[i];
            splash.Age += dt;
            if (splash.Age > splash.FadeIn + splash.Hold + splash.FadeOut)
                _splashes.RemoveAt(i);
        }
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.ScreenHandle;
        var bounds = (UIBox2) args.ViewportBounds;
        var size = bounds.Size;

        if (_flash > 0.001f)
            handle.DrawRect(bounds, _flashColor.WithAlpha(_flash));

        var minDimension = MathF.Min(size.X, size.Y);
        if (minDimension <= 0f)
            return;

        foreach (var splash in _splashes)
        {
            var alpha = GetAlpha(splash);
            if (alpha <= 0.001f)
                continue;

            var splashSize = splash.Size * minDimension;
            var center = bounds.TopLeft + splash.Position * size;
            var rect = UIBox2.FromDimensions(center - splashSize * 0.5f, splashSize);

            handle.DrawTextureRect(splash.Texture, rect, splash.Color.WithAlpha(alpha * splash.MaxAlpha));
        }
    }

    private static float GetAlpha(Splash splash)
    {
        if (splash.Age <= 0f)
            return 0f;

        if (splash.Age < splash.FadeIn)
            return Smooth(splash.Age / splash.FadeIn);

        if (splash.Age < splash.FadeIn + splash.Hold)
            return 1f;

        var fadeAge = splash.Age - splash.FadeIn - splash.Hold;
        return MathF.Max(0f, 1f - Smooth(fadeAge / splash.FadeOut));
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private sealed class Splash
    {
        public Texture Texture = default!;
        public Vector2 Position;
        public Vector2 Size;
        public float Age;
        public float FadeIn;
        public float Hold;
        public float FadeOut;
        public float MaxAlpha;
        public Color Color;
    }
}
