using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.Backmen.Surgery.Controls;

public enum ProtocolStepState
{
    Complete,
    Current,
    Locked,
}

/// <summary>
///     ReBELL 2: узел протокола операции. Рисует вертикальную линию-связку и сам узел,
///     реагирует на состояние (выполнено / сейчас / заблокировано).
/// </summary>
public sealed class ProtocolStepNode : Control
{
    private ProtocolStepState _state = ProtocolStepState.Locked;
    private float _time;

    public ProtocolStepState State
    {
        get => _state;
        set => _state = value;
    }

    public ProtocolStepNode()
    {
        MinSize = new Vector2(44, 50);
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_state == ProtocolStepState.Current)
            _time += args.DeltaSeconds;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var center = new Vector2(PixelWidth / 2f, PixelHeight / 2f);
        var lineColor = _state == ProtocolStepState.Locked
            ? Color.FromHex("#2A2A35")
            : Color.FromHex("#4A2473");

        var nodeOffset = _state == ProtocolStepState.Current ? 13f : 11f;
        handle.DrawLine(new Vector2(center.X, 0f), new Vector2(center.X, MathF.Max(0f, center.Y - nodeOffset)), lineColor);
        handle.DrawLine(new Vector2(center.X, center.Y + nodeOffset), new Vector2(center.X, PixelHeight), lineColor);

        switch (_state)
        {
            case ProtocolStepState.Complete:
                handle.DrawCircle(center, 10f, Color.FromHex("#663399"));
                handle.DrawCircle(center, 10f, Color.FromHex("#B58CE6"), false);
                handle.DrawLine(center + new Vector2(-4f, 0f), center + new Vector2(-1f, 4f), Color.FromHex("#F2ECFA"));
                handle.DrawLine(center + new Vector2(-1f, 4f), center + new Vector2(5f, -4f), Color.FromHex("#F2ECFA"));
                break;

            case ProtocolStepState.Current:
            {
                var pulse = 13f + MathF.Sin(_time * 5f) * 1.5f;
                handle.DrawCircle(center, pulse, Color.FromHex("#C9A8F0"), false);
                handle.DrawCircle(center, 10f, Color.FromHex("#4A2473"));
                handle.DrawCircle(center, 10f, Color.FromHex("#B58CE6"), false);
                handle.DrawCircle(center, 4f, Color.FromHex("#C9A8F0"));
                break;
            }

            default:
                handle.DrawCircle(center, 9f, Color.FromHex("#15151B"));
                handle.DrawCircle(center, 9f, Color.FromHex("#3A3A46"), false);
                break;
        }
    }
}
