using System;
using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.Backmen.Surgery.Controls;

/// <summary>
/// A surgery step button that fills from left to right while the server-side step DoAfter runs.
/// </summary>
public sealed class SurgeryProgressButton : Button
{
    private float _progress;
    private float _duration;
    private float _elapsed;
    private bool _running;

    public bool IsProgressing => _running;

    public void StartProgress(float duration)
    {
        _duration = MathF.Max(0.05f, duration);
        _elapsed = 0f;
        _progress = 0f;
        _running = true;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (!_running)
            return;

        _elapsed += args.DeltaSeconds;
        _progress = Math.Clamp(_elapsed / _duration, 0f, 1f);
        if (_elapsed >= _duration)
            _running = false;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (_progress <= 0f)
            return;

        var fillWidth = PixelWidth * _progress;
        handle.DrawRect(new UIBox2(0f, 0f, fillWidth, PixelHeight),
            Color.FromHex("#8A5FBF").WithAlpha(0.55f));

        if (_progress < 1f && fillWidth > 0f)
            handle.DrawLine(new Vector2(fillWidth, 0f), new Vector2(fillWidth, PixelHeight),
                Color.FromHex("#C9A8F0").WithAlpha(0.9f));
    }
}
