// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from ArcaneSS14/arcane (Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs).

using Content.Client.Humanoid;
using Content.Shared.Humanoid;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private bool _updatingHairGradientControls;
    private bool _settingHairGradientFromUi;
    private HairGradientHarmony? _hairGradientHarmony;
    private int _hairGradientVariant;

    private void InitializeHairGradient()
    {
        HairGradientStyleButton.AddItem(
            Loc.GetString("humanoid-profile-editor-hair-gradient-style-ombre"),
            (int) HairGradientStyle.Ombre);
        HairGradientStyleButton.AddItem(
            Loc.GetString("humanoid-profile-editor-hair-gradient-style-split"),
            (int) HairGradientStyle.Split);
        HairGradientStyleButton.AddItem(
            Loc.GetString("humanoid-profile-editor-hair-gradient-style-underdye"),
            (int) HairGradientStyle.Underdye);
        HairGradientStyleButton.AddItem(
            Loc.GetString("humanoid-profile-editor-hair-gradient-style-streaks"),
            (int) HairGradientStyle.Streaks);

        HairGradientStyleButton.OnItemSelected += args =>
        {
            HairGradientStyleButton.SelectId(args.Id);
            UpdateHairGradientLabels();
            OnHairGradientChanged();
        };

        HairGradientRootsSelector.OnColorChanged += _ =>
        {
            _hairGradientHarmony = null;
            OnHairGradientChanged();
        };
        HairGradientTipsSelector.OnColorChanged += _ => OnHairGradientChanged();
        HairGradientOffsetSlider.OnValueChanged += _ =>
        {
            UpdateHairGradientLabels();
            OnHairGradientChanged();
        };

        HairGradientLightenButton.OnPressed += _ => SuggestHairGradientTips(HairGradientHarmony.Lighten);
        HairGradientAnalogousButton.OnPressed += _ => SuggestHairGradientTips(HairGradientHarmony.Analogous);
        HairGradientContrastButton.OnPressed += _ => SuggestHairGradientTips(HairGradientHarmony.Contrast);
        HairGradientSwapButton.OnPressed += _ =>
        {
            (HairGradientRootsSelector.Color, HairGradientTipsSelector.Color) =
                (HairGradientTipsSelector.Color, HairGradientRootsSelector.Color);
            _hairGradientHarmony = null;
            OnHairGradientChanged();
        };

        HairGradientEnabled.OnToggled += args =>
        {
            if (Profile == null || _updatingHairGradientControls)
                return;

            HairGradientColorContainer.Visible = args.Pressed;

            // Seed only when the marking has no saved gradient yet so re-enabling keeps prior colors.
            if (args.Pressed && _markingsModel.GetHairMarking() is { } hairMarking &&
                hairMarking.HairGradient == null)
            {
                var hairColor = hairMarking.MarkingColors.Count > 0
                    ? hairMarking.MarkingColors[0]
                    : Color.Black;
                HairGradientRootsSelector.Color = hairColor;
                HairGradientTipsSelector.Color =
                    HairGradientPalette.Suggest(hairColor, HairGradientHarmony.Lighten, 0);
            }

            OnHairGradientChanged();
        };

        _markingsModel.MarkingsChanged += (_, layer) =>
        {
            if (layer == HumanoidVisualLayers.Hair && !_settingHairGradientFromUi)
                UpdateHairGradientControls();
        };
        _markingsModel.MarkingsReset += UpdateHairGradientControls;

        UpdateHairGradientControls();
    }

    private void OnHairGradientChanged()
    {
        if (Profile == null || _updatingHairGradientControls || _settingHairGradientFromUi)
            return;

        if (_markingsModel.GetHairMarking() == null)
            return;

        if (!_markingsModel.IsHairGradientCustomizable())
            return;

        var style = (HairGradientStyle) HairGradientStyleButton.SelectedId;
        if (!Enum.IsDefined(style))
            style = HairGradientStyle.Ombre;

        var gradient = new HairGradientData
        {
            Enabled = HairGradientEnabled.Pressed,
            Roots = HairGradientRootsSelector.Color,
            Tips = HairGradientTipsSelector.Color,
            Style = style,
            Offset = Math.Clamp(HairGradientOffsetSlider.Value / 100f, 0f, 1f),
        };

        _settingHairGradientFromUi = true;
        try
        {
            _markingsModel.SetHairGradient(gradient);
        }
        finally
        {
            _settingHairGradientFromUi = false;
        }
    }

    private void SuggestHairGradientTips(HairGradientHarmony harmony)
    {
        var variant = _hairGradientHarmony == harmony ? _hairGradientVariant + 1 : 0;
        HairGradientTipsSelector.Color =
            HairGradientPalette.Suggest(HairGradientRootsSelector.Color, harmony, variant);
        OnHairGradientChanged();
        _hairGradientHarmony = harmony;
        _hairGradientVariant = variant;
    }

    private void UpdateHairGradientLabels()
    {
        var style = (HairGradientStyle) HairGradientStyleButton.SelectedId;
        var offsetVal = (int) HairGradientOffsetSlider.Value;

        switch (style)
        {
            case HairGradientStyle.Split:
                HairGradientRootsLabel.Text = Loc.GetString("humanoid-profile-editor-hair-gradient-roots-split");
                HairGradientTipsLabel.Text = Loc.GetString("humanoid-profile-editor-hair-gradient-tips-split");
                HairGradientOffsetLabel.Text = Loc.GetString(
                    "humanoid-profile-editor-hair-gradient-offset-split", ("value", offsetVal));
                break;
            case HairGradientStyle.Underdye:
                HairGradientRootsLabel.Text = Loc.GetString("humanoid-profile-editor-hair-gradient-roots-underdye");
                HairGradientTipsLabel.Text = Loc.GetString("humanoid-profile-editor-hair-gradient-tips-underdye");
                HairGradientOffsetLabel.Text = Loc.GetString(
                    "humanoid-profile-editor-hair-gradient-offset-underdye", ("value", offsetVal));
                break;
            case HairGradientStyle.Streaks:
                HairGradientRootsLabel.Text = Loc.GetString("humanoid-profile-editor-hair-gradient-roots-streaks");
                HairGradientTipsLabel.Text = Loc.GetString("humanoid-profile-editor-hair-gradient-tips-streaks");
                HairGradientOffsetLabel.Text = Loc.GetString(
                    "humanoid-profile-editor-hair-gradient-offset-streaks", ("value", offsetVal));
                break;
            default:
                HairGradientRootsLabel.Text = Loc.GetString("humanoid-profile-editor-hair-gradient-roots-ombre");
                HairGradientTipsLabel.Text = Loc.GetString("humanoid-profile-editor-hair-gradient-tips-ombre");
                HairGradientOffsetLabel.Text = Loc.GetString(
                    "humanoid-profile-editor-hair-gradient-offset-ombre", ("value", offsetVal));
                break;
        }
    }

    private void UpdateHairGradientControls()
    {
        _updatingHairGradientControls = true;
        try
        {
            _hairGradientHarmony = null;
            HairGradientColorContainer.Visible = false;

            if (Profile == null || _markingsModel.GetHairMarking() is not { } hairMarking ||
                !_markingsModel.IsHairGradientCustomizable())
            {
                HairGradientContainer.Visible = false;
                HairGradientEnabled.Pressed = false;
                return;
            }

            HairGradientContainer.Visible = true;

            var hairColor = hairMarking.MarkingColors.Count > 0
                ? hairMarking.MarkingColors[0]
                : Color.Black;
            var gradient = hairMarking.HairGradient;

            HairGradientEnabled.Pressed = gradient?.Enabled == true;
            HairGradientColorContainer.Visible = HairGradientEnabled.Pressed;
            HairGradientRootsSelector.Color = gradient?.Roots ?? hairColor;
            HairGradientTipsSelector.Color = gradient?.Tips ?? hairColor;
            HairGradientStyleButton.SelectId((int) (gradient?.Style ?? HairGradientStyle.Ombre));
            HairGradientOffsetSlider.Value = MathF.Round((gradient?.Offset ?? 0.5f) * 100f);

            UpdateHairGradientLabels();
        }
        finally
        {
            _updatingHairGradientControls = false;
        }
    }
}
