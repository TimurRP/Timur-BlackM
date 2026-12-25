using Content.Client.Resources;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client._BlackM.Lobby.Terminal;

internal static class TerminalChat
{
    public static void Apply(ChatInputBox composer, Font body, Font action)
    {
        var resources = IoCManager.Resolve<IResourceCache>();
        var accent = LobbyPalette.Accent;
        var edge = LobbyPalette.StrongBorder;
        var panel = LobbyPalette.Panel;
        var field = LobbyPalette.Field;
        var text = LobbyPalette.Text;
        var hint = LobbyPalette.Muted;
        var selected = accent.WithAlpha(0.28f);
        var sheet = new Stylesheet(
        [
            E<ChatInputBox>().Panel(Box(LobbyPalette.Selected, LobbyPalette.Border, 2)),
            E<LineEdit>().Box(TransparentBox(7)).Font(body).FontColor(text)
                .Prop(LineEdit.StylePropertyCursorColor, accent)
                .Prop(LineEdit.StylePropertySelectionColor, selected),
            E<LineEdit>().Pseudo(LineEdit.StylePseudoClassPlaceholder).FontColor(hint),

            E<Button>().Box(Box(field, edge, 8)),
            E<Button>().PseudoHovered().Box(Box(LobbyPalette.Hover, accent, 8)),
            E<Button>().PseudoPressed().Box(Box(LobbyPalette.Selected, accent, 8)),
            E<Button>().PseudoDisabled().Box(Box(panel, edge, 8)),
            E<Label>().Font(action).FontColor(LobbyPalette.Text),
            E<Button>().ParentOf(E<Label>()).AlignMode(Label.AlignMode.Center),
            E<Button>().PseudoDisabled().ParentOf(E<Label>()).FontColor(hint),
            E<ChannelSelectorButton>().Prop(ChannelSelectorButton.StylePropertyChannelModulate, Color.White),
            E<ChannelSelectorButton>().PseudoHovered().ParentOf(E<Label>()).FontColor(text),
            E<ChannelSelectorButton>().PseudoPressed().ParentOf(E<Label>()).FontColor(text),
            E<ChannelFilterButton>().Prop(ChannelFilterButton.StylePropertyIconColor, accent),
            E<ChannelFilterButton>().PseudoHovered().Prop(ChannelFilterButton.StylePropertyIconColor, text),
            E<ChannelFilterButton>().PseudoPressed().Prop(ChannelFilterButton.StylePropertyIconColor, text),

            E<PanelContainer>().Class(StyleClass.BorderedWindowPanel).Panel(Box(panel, edge, 4)),
            E<CheckBox>().Box(new StyleBoxEmpty()),
            E<BoxContainer>().Class(CheckBox.StyleClassCheckBox).Prop(BoxContainer.StylePropertySeparation, 8),
            E<TextureRect>().Class(CheckBox.StyleClassCheckBox).Modulate(hint)
                .Prop(TextureRect.StylePropertyTexture, resources.GetTexture("/Textures/Interface/Nano/Monotone/monotone_checkbox_unchecked.svg.96dpi.png")),
            E<TextureRect>().Class(CheckBox.StyleClassCheckBox, CheckBox.StyleClassCheckBoxChecked).Modulate(accent)
                .Prop(TextureRect.StylePropertyTexture, resources.GetTexture("/Textures/Interface/Nano/Monotone/monotone_checkbox_checked.svg.96dpi.png")),
            E<VScrollBar>().Prop(ScrollBar.StylePropertyGrabber, Box(edge, field, 5)),
            E<VScrollBar>().PseudoHovered().Prop(ScrollBar.StylePropertyGrabber, Box(hint, field, 5)),
            E<VScrollBar>().Pseudo(ScrollBar.StylePseudoClassGrabbed).Prop(ScrollBar.StylePropertyGrabber, Box(accent, field, 5)),
            E<TextEdit>().Font(body).FontColor(text)
                .Prop(TextEdit.StylePropertyCursorColor, accent)
                .Prop(TextEdit.StylePropertySelectionColor, selected),
            E<TextEdit>().Pseudo(TextEdit.StylePseudoClassPlaceholder).FontColor(hint),
        ]);

        composer.Stylesheet = sheet;
        composer.ChannelSelector.Popup.Stylesheet = sheet;
        composer.FilterButton.Popup.Stylesheet = sheet;
        if (composer.FilterButton.Popup.FindControl<TextEdit>("HighlightEdit").Parent is PanelContainer highlights)
            highlights.PanelOverride = Box(field, edge, 1);

        composer.ChannelSelector.StyleBoxOverride = TransparentBox(8);
        composer.FilterButton.StyleBoxOverride = TransparentBox(8);
        composer.ChannelSelector.Modulate = Color.White;
        composer.ForceRunStyleUpdate();
    }

    private static StyleBoxEmpty TransparentBox(int horizontal) => new()
    {
        ContentMarginLeftOverride = horizontal,
        ContentMarginRightOverride = horizontal,
        ContentMarginTopOverride = 4,
        ContentMarginBottomOverride = 4,
    };

    private static StyleBoxFlat Box(Color background, Color border, int horizontal)
    {
        return new StyleBoxFlat(background)
        {
            BorderColor = border,
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = horizontal,
            ContentMarginRightOverride = horizontal,
            ContentMarginTopOverride = 4,
            ContentMarginBottomOverride = 4,
        };
    }
}
