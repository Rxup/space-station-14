using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.Client.Backmen.UI.Buttons;

[Virtual]
public partial class WhiteLobbyTextButton : TextureButton
{
    [Dependency] private IResourceCache _resourceCache = default!;

    private readonly Font _font;

    private static readonly (Vector2 Offset, float Alpha)[] TextShadowLayers =
    {
        (new Vector2(0f, 1f), 0.12f),
        (new Vector2(0.8f, 1.7f), 0.22f),
        (new Vector2(1.3f, 2.5f), 0.24f),
        (new Vector2(2f, 3.2f), 0.16f),
    };

    private string? _buttonText;

    public string ButtonText
    {
        set => _buttonText = value;
    }

    public WhiteLobbyTextButton()
    {
        IoCManager.InjectDependencies(this);

        _font = new VectorFont(_resourceCache.GetResource<FontResource>("/Fonts/Bedstead/Bedstead.otf"), 15);
    }

    private void RebuildTexture()
    {
        if (_buttonText == null)
            return;

        var fontMeasure = MeasureText(_font, _buttonText);

        var blank = new Image<Rgba32>((int)fontMeasure.X, (int)fontMeasure.Y);
        blank[0, 0] = new Rgba32(0, 0, 0, 0);

        var texture = Texture.LoadFromImage(blank);
        TextureNormal = texture;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        switch (DrawMode)
        {
            case DrawModeEnum.Normal:
                DrawNormal(handle);
                break;
            case DrawModeEnum.Pressed:
                DrawPressed(handle);
                break;
            case DrawModeEnum.Hover:
                DrawHover(handle);
                break;
            case DrawModeEnum.Disabled:
                DrawDisabled(handle);
                break;
        }
    }

    private void DrawNormal(DrawingHandleScreen handle)
    {
        if (string.IsNullOrEmpty(_buttonText))
            return;

        var color = Color.FromHex("#E9E9F2"); // backmen: ui-rebell-lobby

        if (ToggleMode)
            color = Color.FromHex("#B58CE6"); // backmen: ui-rebell-lobby

        DrawText(handle, color);
    }

    private void DrawHover(DrawingHandleScreen handle)
    {
        if (string.IsNullOrEmpty(_buttonText))
            return;

        DrawText(handle, Color.FromHex("#B58CE6")); // backmen: ui-rebell-lobby
    }

    private void DrawDisabled(DrawingHandleScreen handle)
    {
        if (string.IsNullOrEmpty(_buttonText))
            return;

        DrawText(handle, Color.FromHex("#6F6F82")); // backmen: ui-rebell-lobby
    }

    private void DrawPressed(DrawingHandleScreen handle)
    {
        if (string.IsNullOrEmpty(_buttonText))
            return;

        var color = Pressed
            ? Color.FromHex("#8A5FBF") // backmen: ui-rebell-lobby
            : Color.FromHex("#A43B45"); // backmen: ui-rebell-lobby

        DrawText(handle, color);
    }

    private void DrawText(DrawingHandleScreen handle, Color color)
    {
        if (string.IsNullOrEmpty(_buttonText))
            return;

        RebuildTexture();

        var shadow = Color.FromHex("#09050C");
        foreach (var (offset, alpha) in TextShadowLayers)
            handle.DrawString(_font, offset, _buttonText!, shadow.WithAlpha(alpha));

        handle.DrawString(
            _font,
            Vector2.Zero,
            _buttonText!,
            color
        );
    }

    private Vector2 MeasureText(Font font, string text)
    {
        var textSize = font.GetHeight(0.9f);
        var width = textSize * text.Length / 1.5f;

        return new Vector2(width, textSize);
    }
}
