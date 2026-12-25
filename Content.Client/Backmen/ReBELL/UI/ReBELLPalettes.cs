using Content.Client.Stylesheets.Palette;
using Robust.Shared.Maths;

namespace Content.Client.Backmen.ReBELL.UI;

/// <summary>
///     ReBELL 2: палитра «Dark Future» — тёмная база (оттенки чёрного/серого) и
///     Rebecca Purple (<c>#663399</c>) как акцент. Поля заданы явно, чтобы точно попасть
///     в токены и не зависеть от автоматических сдвигов яркости.
/// </summary>
public static class ReBELLPalettes
{
    private static Color Hex(string hex) => Color.FromHex(hex);

    /// <summary>
    ///     Основная тёмная палитра: фон, панели, обычные кнопки.
    /// </summary>
    public static readonly ColorPalette Dark = new(
        Base: Hex("#4A2473"),
        LightnessShift: 0f,
        ChromaShift: 0f,
        // start-backmen: ui-rebell-button-contrast
        // Кнопки заметно светлее панелей, а состояния отличаются друг от друга.
        Element: Hex("#49386B"),
        HoveredElement: Hex("#604B8C"),
        PressedElement: Hex("#7659B3"),
        DisabledElement: Hex("#2B2439"),
        // end-backmen: ui-rebell-button-contrast
        Background: Hex("#0E0E12"),
        BackgroundLight: Hex("#15151B"),
        BackgroundDark: Hex("#07070A"),
        Text: Hex("#E9E9F2"),
        TextDark: Hex("#A8A8B8"));

    /// <summary>
    ///     Вторичная тёмная палитра: панели, списки, активные вкладки.
    /// </summary>
    public static readonly ColorPalette Surface = new(
        Base: Hex("#4A2473"),
        LightnessShift: 0f,
        ChromaShift: 0f,
        Element: Hex("#4A2473"),
        HoveredElement: Hex("#663399"),
        PressedElement: Hex("#8A5FBF"),
        DisabledElement: Hex("#3A3A46"),
        Background: Hex("#121218"),
        BackgroundLight: Hex("#1A1A22"),
        BackgroundDark: Hex("#0A0A0D"),
        Text: Hex("#D8D8E4"),
        TextDark: Hex("#8A8A9A"));

    /// <summary>
    ///     Акцентная палитра Rebecca Purple: заголовки, выделение, разделители.
    /// </summary>
    public static readonly ColorPalette Purple = new(
        Base: Hex("#4A2473"),
        LightnessShift: 0f,
        ChromaShift: 0f,
        Element: Hex("#663399"),
        HoveredElement: Hex("#8A5FBF"),
        PressedElement: Hex("#4A2473"),
        DisabledElement: Hex("#3A2A50"),
        Background: Hex("#241238"),
        BackgroundLight: Hex("#2E1547"),
        BackgroundDark: Hex("#1A0D2A"),
        Text: Hex("#663399"),
        TextDark: Hex("#4A2473"));

    /// <summary>
    ///     Приглушённый зелёный — только для семантики (здоровье/готовность).
    /// </summary>
    public static readonly ColorPalette Positive = new(
        Base: Hex("#4E8A5C"),
        LightnessShift: 0f,
        ChromaShift: 0f,
        Element: Hex("#4E8A5C"),
        HoveredElement: Hex("#5FA36F"),
        PressedElement: Hex("#3A6B47"),
        DisabledElement: Hex("#2A3F30"),
        Background: Hex("#12241A"),
        BackgroundLight: Hex("#1A3324"),
        BackgroundDark: Hex("#0B1810"),
        Text: Hex("#7FBF8E"),
        TextDark: Hex("#5E9A6C"));

    /// <summary>
    ///     Приглушённый красный — только для семантики (урон/опасность/админ).
    /// </summary>
    public static readonly ColorPalette Negative = new(
        Base: Hex("#A43B45"),
        LightnessShift: 0f,
        ChromaShift: 0f,
        Element: Hex("#A43B45"),
        HoveredElement: Hex("#C04A55"),
        PressedElement: Hex("#7A2A33"),
        DisabledElement: Hex("#4A2A2E"),
        Background: Hex("#2A1216"),
        BackgroundLight: Hex("#38181D"),
        BackgroundDark: Hex("#1A0B0E"),
        Text: Hex("#E08A93"),
        TextDark: Hex("#B25A63"));
}
