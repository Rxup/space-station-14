using System.Numerics;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client.Backmen.Surgery.Controls;

/// <summary>
///     ReBELL 2: карточка операции в стиле «терминала» — тёмная кнопка с фиолетовой полосой,
///     иконкой, названием и метками шагов/приоритета.
/// </summary>
public sealed class ProcedureCard : Button
{
    private readonly PanelContainer _bar;
    private readonly Label _title;

    public ProcedureCard(string title, string? subtitle, Texture? icon, string? badge, string? priority)
    {
        HorizontalExpand = true;
        MinHeight = 56;
        AddStyleClass(StyleClass.ButtonOpenBoth);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 8,
            Margin = new Thickness(8, 5, 10, 5),
        };

        _bar = new PanelContainer
        {
            MinSize = new Vector2(3, 0),
            VerticalExpand = true,
            PanelOverride = new StyleBoxFlat(Color.FromHex("#663399")),
        };
        root.AddChild(_bar);

        if (icon != null)
        {
            root.AddChild(new TextureRect
            {
                Texture = icon,
                MinSize = new Vector2(28, 28),
                Stretch = TextureRect.StretchMode.KeepCentered,
                VerticalAlignment = Control.VAlignment.Center,
            });
        }

        var texts = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalAlignment = Control.VAlignment.Center,
            SeparationOverride = 2,
        };
        _title = new Label { Text = title };
        texts.AddChild(_title);
        texts.AddChild(new Label
        {
            Text = subtitle ?? string.Empty,
            StyleClasses = { StyleClass.LabelSubText },
        });
        root.AddChild(texts);

        var right = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            VerticalAlignment = Control.VAlignment.Center,
            HorizontalAlignment = Control.HAlignment.Right,
        };
        if (!string.IsNullOrEmpty(badge))
        {
            right.AddChild(new Label
            {
                Text = badge,
                FontOverride = null,
                FontColorOverride = Color.FromHex("#B58CE6"),
            });
        }
        if (!string.IsNullOrEmpty(priority))
        {
            right.AddChild(new Label
            {
                Text = priority,
                StyleClasses = { StyleClass.LabelSubText },
            });
        }
        root.AddChild(right);

        AddChild(root);
        SetSelected(false);
    }

    public void SetSelected(bool selected)
    {
        _bar.Visible = selected;
        _title.FontColorOverride = selected ? Color.FromHex("#B58CE6") : Color.FromHex("#E9E9F2");
    }
}
