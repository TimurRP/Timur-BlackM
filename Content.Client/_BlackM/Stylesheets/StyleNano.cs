using Content.Client._BlackM.Lobby.Terminal;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.Stylesheets;

[CommonSheetlet]
public sealed class StyleNano : Sheetlet<PalettedStylesheet>
{
    public const string StyleClassPanelTerminalBlackM = "PanelTerminalBlackM";
    public const string StyleClassButtonTerminalBlackM = "ButtonTerminalBlackM";
    public const string StyleClassIconButtonTerminalBlackM = "IconButtonTerminalBlackM";
    public const string StyleClassLabelTerminalBlackM = "LabelTerminalBlackM";
    public const string StyleClassJobButtonTerminalBlackM = "JobButtonTerminalBlackM";
    public const string StyleClassTabContainerTerminalBlackM = "TabContainerTerminalBlackM";
    public const string StyleClassItemListTerminalBlackM = "ItemListTerminalBlackM";
    public const string StyleClassSliderTerminalBlackM = "SliderTerminalBlackM";
    public const string StyleClassLineEditTerminalBlackM = "LineEditTerminalBlackM";
    public const string StyleClassFlatButtonTerminalBlackM = "FlatButtonTerminalBlackM";
    public const string StyleClassActionButtonTerminalBlackM = "ActionButtonTerminalBlackM";
    public const string StyleClassAccentButtonTerminalBlackM = "AccentButtonTerminalBlackM";
    public const string StyleClassOptionsTerminalBlackM = "OptionsTerminalBlackM";
    public const string StyleClassHairEditorButton = "HairEditorButton";

    public override StyleRule[] GetRules(PalettedStylesheet sheet, object config)
    {
        var font = TerminalFonts.Bold(ResCache, 12);
        var lobbyBody = LobbyTypography.CreateBodyFont(ResCache);

        StyleRule Caption(string name, Color color) => E<Button>().Class(name).ParentOf(E<Label>())
            .Font(font).AlignMode(Label.AlignMode.Center).FontColor(color);

        return
        [
            E<PanelContainer>().Class(StyleClassPanelTerminalBlackM)
                .Panel(Box(LobbyPalette.PanelOverlay, LobbyPalette.Border, 8, 6)),
            E<Popup>().Class(StyleClassOptionsTerminalBlackM)
                .ParentOf(E<PanelContainer>().Class(OptionButton.StyleClassOptionsBackground))
                .Panel(Box(LobbyPalette.Panel, LobbyPalette.Border)),
            E<Label>().Class(StyleClassLabelTerminalBlackM).Font(font).FontColor(LobbyPalette.Text),

            .. States<Button>(StyleClassButtonTerminalBlackM,
                Box(LobbyPalette.Field, LobbyPalette.StrongBorder, 12, 5),
                Box(LobbyPalette.Hover, LobbyPalette.Accent, 12, 5),
                Box(LobbyPalette.Selected, LobbyPalette.Focus, 12, 5, new Thickness(2)),
                Box(LobbyPalette.Panel, LobbyPalette.Border, 12, 5)),
            Caption(StyleClassButtonTerminalBlackM, LobbyPalette.Text),

            .. States<ContainerButton>(StyleClassHairEditorButton,
                Box(LobbyPalette.Field, LobbyPalette.Text, 10, 2, new Thickness(2)),
                Box(LobbyPalette.Hover, LobbyPalette.Accent, 10, 2, new Thickness(2)),
                Box(LobbyPalette.Selected, LobbyPalette.Focus, 10, 2, new Thickness(2)),
                Box(LobbyPalette.Field, LobbyPalette.StrongBorder, 10, 2, new Thickness(2))),

            .. States<Button>(StyleClassIconButtonTerminalBlackM,
                Box(LobbyPalette.Field, LobbyPalette.Border, 5, 4),
                Box(LobbyPalette.Hover, LobbyPalette.Accent, 5, 4),
                Box(LobbyPalette.Selected, LobbyPalette.Focus, 5, 4, new Thickness(2)),
                Box(LobbyPalette.Panel, LobbyPalette.Border, 5, 4)),
            E<Button>().Class(StyleClassIconButtonTerminalBlackM).PseudoDisabled().ParentOf(E<TextureRect>())
                .Modulate(LobbyPalette.DisabledText),

            .. States<Button>(StyleClassAccentButtonTerminalBlackM,
                Box(LobbyPalette.Selected, LobbyPalette.StrongBorder, 12, 6),
                Box(LobbyPalette.Hover, LobbyPalette.Accent, 12, 6),
                Box(LobbyPalette.Selected, LobbyPalette.Focus, 12, 6, new Thickness(2)),
                Box(LobbyPalette.Panel, LobbyPalette.Border, 12, 6)),
            Caption(StyleClassAccentButtonTerminalBlackM, LobbyPalette.Accent),

            .. States<ContainerButton>(StyleClassJobButtonTerminalBlackM,
                Box(LobbyPalette.Field, LobbyPalette.StrongBorder, 10, 4),
                Box(LobbyPalette.Hover, LobbyPalette.Accent, 10, 4),
                Box(LobbyPalette.Selected, LobbyPalette.Focus, 10, 4, new Thickness(2)),
                Box(LobbyPalette.Panel, LobbyPalette.Border, 10, 4)),

            .. States<ContainerButton>(StyleClassFlatButtonTerminalBlackM,
                Box(Color.Transparent, null, 12, 5),
                Box(LobbyPalette.Hover, LobbyPalette.Accent, 12, 5, new Thickness(3, 0, 0, 0)),
                Box(LobbyPalette.Selected, LobbyPalette.Accent, 12, 5, new Thickness(0, 0, 0, 2)),
                Box(LobbyPalette.Panel, null, 12, 5)),
            Caption(StyleClassFlatButtonTerminalBlackM, LobbyPalette.Text),

            .. States<ContainerButton>(StyleClassActionButtonTerminalBlackM,
                Box(LobbyPalette.Accent, LobbyPalette.Accent, 16, 8),
                Box(LobbyPalette.Text, LobbyPalette.Focus, 16, 8, new Thickness(2)),
                Box(LobbyPalette.Selected, LobbyPalette.Focus, 16, 8, new Thickness(2)),
                Box(LobbyPalette.Panel, LobbyPalette.Border, 16, 8)),
            Caption(StyleClassActionButtonTerminalBlackM, LobbyPalette.OnAccent),
            E<Button>().Class(StyleClassActionButtonTerminalBlackM).PseudoPressed()
                .ParentOf(E<Label>()).FontColor(LobbyPalette.Text),
            E<Button>().Class(StyleClassActionButtonTerminalBlackM).PseudoDisabled()
                .ParentOf(E<Label>()).FontColor(LobbyPalette.DisabledText),

            E<TabContainer>().Class(StyleClassTabContainerTerminalBlackM)
                .Prop(TabContainer.StylePropertyPanelStyleBox, Box(LobbyPalette.Panel, LobbyPalette.Border))
                .Prop(TabContainer.StylePropertyTabStyleBox, Box(LobbyPalette.Selected, LobbyPalette.StrongBorder, 8, 3))
                .Prop(TabContainer.StylePropertyTabStyleBoxInactive, Box(LobbyPalette.Field, LobbyPalette.Border, 8, 3))
                .Prop(TabContainer.stylePropertyTabFontColor, LobbyPalette.Text)
                .Prop(TabContainer.StylePropertyTabFontColorInactive, LobbyPalette.Muted),
            E<ItemList>().Class(StyleClassItemListTerminalBlackM)
                .Prop(ItemList.StylePropertyBackground, Box(LobbyPalette.Background, LobbyPalette.Border))
                .Prop(ItemList.StylePropertyItemBackground, Item(Color.Transparent))
                .Prop(ItemList.StylePropertyDisabledItemBackground, Item(LobbyPalette.Panel))
                .Prop(ItemList.StylePropertySelectedItemBackground, Item(LobbyPalette.Selected, LobbyPalette.StrongBorder)),
            E<Slider>().Class(StyleClassSliderTerminalBlackM)
                .Prop(Slider.StylePropertyBackground, Box(LobbyPalette.Field, LobbyPalette.Border, vertical: 7))
                .Prop(Slider.StylePropertyForeground, Box(Color.Transparent))
                .Prop(Slider.StylePropertyFill, Box(LobbyPalette.StrongBorder))
                .Prop(Slider.StylePropertyGrabber, Box(LobbyPalette.Accent, null, 5, 9)),
            E<LineEdit>().Class(StyleClassLineEditTerminalBlackM).Font(font).FontColor(LobbyPalette.Text)
                .Prop(LineEdit.StylePropertyCursorColor, LobbyPalette.Focus)
                .Prop(LineEdit.StylePropertySelectionColor, LobbyPalette.StrongBorder.WithAlpha(0.5f))
                .Prop(LineEdit.StylePropertyStyleBox, Box(LobbyPalette.Field, LobbyPalette.StrongBorder, 6, 3)),
            E<LineEdit>().Class(StyleClassLineEditTerminalBlackM).Pseudo(LineEdit.StylePseudoClassPlaceholder)
                .FontColor(LobbyPalette.Muted),

            E<RichTextLabel>().Class(LobbyTypography.BodyClass).Font(lobbyBody),
            E<OutputPanel>().Class(LobbyTypography.BodyClass).Font(lobbyBody),
            E<LineEdit>().Class(LobbyTypography.BodyClass).Font(lobbyBody),
            E<TextEdit>().Class(LobbyTypography.BodyClass).Font(lobbyBody).FontColor(LobbyPalette.Text)
                .Prop(TextEdit.StylePropertyCursorColor, LobbyPalette.Focus)
                .Prop(TextEdit.StylePropertySelectionColor, LobbyPalette.StrongBorder.WithAlpha(0.5f)),
            E<TextEdit>().Class(LobbyTypography.BodyClass).Pseudo(TextEdit.StylePseudoClassPlaceholder)
                .FontColor(LobbyPalette.Muted),
            E<ItemList>().Class(LobbyTypography.BodyClass).Font(lobbyBody),
            E<TabContainer>().Class(LobbyTypography.BodyClass).Font(lobbyBody),
        ];
    }

    private static StyleRule[] States<TButton>(string name, StyleBox normal, StyleBox hovered, StyleBox pressed,
        StyleBox disabled) where TButton : ContainerButton
    {
        return
        [
            E<TButton>().Class(name).PseudoNormal().Box(normal),
            E<TButton>().Class(name).PseudoHovered().Box(hovered),
            E<TButton>().Class(name).PseudoPressed().Box(pressed),
            E<TButton>().Class(name).PseudoDisabled().Box(disabled),
            E<ContainerButton>().Class(name, ContainerButton.StyleClassButton).PseudoNormal().Modulate(Color.White),
            E<ContainerButton>().Class(name, ContainerButton.StyleClassButton).PseudoHovered().Modulate(Color.White),
            E<ContainerButton>().Class(name, ContainerButton.StyleClassButton).PseudoPressed().Modulate(Color.White),
            E<ContainerButton>().Class(name, ContainerButton.StyleClassButton).PseudoDisabled().Modulate(Color.White),
            E<TButton>().Class(name).PseudoDisabled().ParentOf(E<Label>()).FontColor(LobbyPalette.DisabledText),
        ];
    }

    private static StyleBoxFlat Box(
        Color background,
        Color? border = null,
        float? horizontal = null,
        float? vertical = null,
        Thickness? thickness = null)
    {
        var box = new StyleBoxFlat(background)
        {
            ContentMarginLeftOverride = horizontal,
            ContentMarginRightOverride = horizontal,
            ContentMarginTopOverride = vertical,
            ContentMarginBottomOverride = vertical,
        };

        if (border is { } color)
        {
            box.BorderColor = color;
            box.BorderThickness = thickness ?? new Thickness(1);
        }

        return box;
    }

    private static StyleBoxFlat Item(Color background, Color? border = null)
    {
        var box = Box(background, border, vertical: 2);
        box.ContentMarginLeftOverride = 4;
        return box;
    }
}
