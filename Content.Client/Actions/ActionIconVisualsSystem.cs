using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client.Actions;

public sealed partial class ActionIconVisualsSystem : VisualizerSystem<ActionComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, ActionComponent comp, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;

        // start-backmen: action-toggle-visuals
        // A blank layer can be reserved by GenericVisualizer even if the action prototype has no
        // IconToggled sprite. Do not treat that layer as a real alternate icon.
        var hasToggledLayer = SpriteSystem.TryGetLayer(
                (uid, args.Sprite),
                ActionVisuals.IconToggled,
                out var toggledLayer,
                false)
            && (toggledLayer!.ActualState != null || toggledLayer.Texture != null);

        if (AppearanceSystem.TryGetData<SpriteSpecifier>(uid, ActionState.DynamicIcon, out var icon, args.Component))
        {
            if (icon is SpriteSpecifier.EntityPrototype)
                SpriteSystem.LayerSetTexture((uid, args.Sprite), ActionVisuals.Icon, SpriteSystem.Frame0(icon));
            else
                SpriteSystem.LayerSetSprite((uid, args.Sprite), ActionVisuals.Icon, icon);
        }

        if (AppearanceSystem.TryGetData<Color>(uid, ActionState.Color, out var color, args.Component))
        {
            SpriteSystem.LayerSetColor((uid, args.Sprite), ActionVisuals.Icon, color);

            if (hasToggledLayer)
                SpriteSystem.LayerSetColor((uid, args.Sprite), ActionVisuals.IconToggled, color);
        }

        if (hasToggledLayer)
        {
            var toggled = AppearanceSystem.TryGetData<bool>(uid, ActionState.Toggled, out var isToggled, args.Component)
                && isToggled;
            SpriteSystem.LayerSetVisible((uid, args.Sprite), ActionVisuals.Icon, !toggled);
            SpriteSystem.LayerSetVisible((uid, args.Sprite), ActionVisuals.IconToggled, toggled);
        }
        // end-backmen: action-toggle-visuals
    }
}
