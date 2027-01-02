using System.Linq;
using Content.Client._BlackM.Lobby.Terminal;
using Content.Client.Humanoid;
using Content.Client.Stylesheets;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private void InitializeTerminalMarkings()
    {
        HairLauncher.Configure(_entManager, () => Profile, () => CharacterSlot, style =>
        {
            if (Profile == null)
                return;
            Profile = style == null ? Profile.WithCustomHairStyle((Guid?)null) : Profile.WithCustomHairStyle(style);
            ReloadProfilePreview();
        });
        BellyPicker.Configure(_entManager, _prototypeManager, _markingsModel, () => Profile);
        ApplyMarkingBranch(Markings);
    }

    private static void ApplyMarkingBranch(Control root)
    {
        TerminalStyler.ApplyTree(root, true);
        TerminalSounds.AttachAll(root);
        StyleMarkingControls(root);
    }

    private static void StyleMarkingControls(Control control)
    {
        switch (control)
        {
            case TabContainer tabs:
                tabs.AddStyleClass(StyleNano.StyleClassTabContainerTerminalBlackM);
                tabs.AddStyleClass(MarkingTerminalSheetlet.Editor);
                tabs.OnChildAdded += ApplyMarkingBranch;
                break;
            case LayerMarkingPicker picker:
                if (picker.IsEarLayer || picker.IsBellyLayer)
                    Robust.Client.UserInterface.Controls.TabContainer.SetTabVisible(picker, false);
                picker.Margin = new Thickness(6);
                picker.SeparationOverride = 6;
                break;
            case LineEdit { Parent: LayerMarkingPicker } search:
                search.AddStyleClass(StyleNano.StyleClassLineEditTerminalBlackM);
                search.AddStyleClass(MarkingTerminalSheetlet.Editor);
                search.MinHeight = 30;
                break;
            case GridContainer items:
                items.Margin = new Thickness(0, 2, 4, 2);
                items.HSeparationOverride = 8;
                items.VSeparationOverride = 6;
                break;
            case BoxContainer { Parent: LayerMarkingOrderer } order:
                order.OnChildAdded += ApplyMarkingBranch;
                break;
            case BoxContainer { Parent: LayerMarkingItem, Orientation: BoxContainer.LayoutOrientation.Vertical } colors:
                colors.OnChildAdded += ApplyMarkingBranch;
                break;
            case BoxContainer { Parent: LayerMarkingItem or LayerMarkingPicker } row:
                row.AddStyleClass(MarkingTerminalSheetlet.Editor);
                row.SeparationOverride = 6;
                break;
            case PanelContainer panel when panel.Children.Any(child => child is LayeredTextureRect):
                panel.SetOnlyStyleClass(MarkingTerminalSheetlet.Preview);
                break;
            case Button { Parent.Parent: LayerMarkingItem } button when !string.IsNullOrEmpty(button.Text):
                button.ClipText = true;
                button.ToolTip ??= button.Text;
                break;
            case ColorSelectorSliders:
                return;
        }

        foreach (var child in control.Children)
            StyleMarkingControls(child);
    }
}
