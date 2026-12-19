using Content.Client.Stylesheets.Palette;
using Content.Client.Backmen.ReBELL.UI; // backmen: ui-rebell-palettes

namespace Content.Client.Stylesheets.Stylesheets;

public partial class NanotrasenStylesheet
{
    // start-backmen: ui-rebell-palettes
    public override ColorPalette PrimaryPalette => ReBELLPalettes.Dark;
    public override ColorPalette SecondaryPalette => ReBELLPalettes.Surface;
    public override ColorPalette PositivePalette => ReBELLPalettes.Positive;
    public override ColorPalette NegativePalette => ReBELLPalettes.Negative;
    public override ColorPalette HighlightPalette => ReBELLPalettes.Purple;
    // end-backmen: ui-rebell-palettes
}
