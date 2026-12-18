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
    public const string StyleClassLabelTerminalBlackM = "LabelTerminalBlackM";
    public const string StyleClassJobButtonTerminalBlackM = "JobButtonTerminalBlackM";
    public const string StyleClassTabContainerTerminalBlackM = "TabContainerTerminalBlackM";
    public const string StyleClassItemListTerminalBlackM = "ItemListTerminalBlackM";
    public const string StyleClassSliderTerminalBlackM = "SliderTerminalBlackM";
    public const string StyleClassLineEditTerminalBlackM = "LineEditTerminalBlackM";
    public const string StyleClassFlatButtonTerminalBlackM = "FlatButtonTerminalBlackM";
    public const string StyleClassActionButtonTerminalBlackM = "ActionButtonTerminalBlackM";
    public const string StyleClassAccentButtonTerminalBlackM = "AccentButtonTerminalBlackM";

    public static readonly Color NanoGold = Color.FromHex("#A88B5E");
    public static readonly Color TerminalGreen = Color.FromHex("#FFB52E");
    public static readonly Color TerminalGreenDim = Color.FromHex("#805019");
    public static readonly Color TerminalBlack = Color.FromHex("#0B0804");

    public override StyleRule[] GetRules(PalettedStylesheet sheet, object config)
    {
        var font = TerminalFonts.Bold(ResCache, 12);
        var edge = TerminalGreenDim.WithAlpha(0.3f);
        var field = Color.FromHex("#24180A");
        var fieldEdge = TerminalGreenDim.WithAlpha(0.85f);
        var disabled = Color.DarkGray.WithAlpha(0.3f);
        var light = Color.FromHex("#FFE29A");

        StyleRule Caption(string name, Color color)
        {
            return E<Button>().Class(name).ParentOf(E<Label>())
                .Font(font)
                .AlignMode(Label.AlignMode.Center)
                .FontColor(color);
        }

        return
        [
            E<PanelContainer>().Class(StyleClassPanelTerminalBlackM)
                .Panel(Box(TerminalBlack.WithAlpha(0.82f), edge, 8, 6)),
            E<Label>().Class(StyleClassLabelTerminalBlackM).Font(font).FontColor(TerminalGreen),

            .. States<Button>(StyleClassButtonTerminalBlackM,
                Box(field, fieldEdge, 12, 5),
                Box(TerminalGreenDim.WithAlpha(0.25f), TerminalGreen, 12, 5),
                Box(TerminalGreenDim.WithAlpha(0.5f), TerminalGreen, 12, 5, new Thickness(2)),
                Box(TerminalBlack, disabled, 12, 5)),
            Caption(StyleClassButtonTerminalBlackM, TerminalGreen),

            .. States<Button>(StyleClassAccentButtonTerminalBlackM,
                Box(Color.FromHex("#FFB52E30"), Color.FromHex("#FFB52EC0"), 12, 6),
                Box(Color.FromHex("#FFB52E55"), light, 12, 6),
                Box(Color.FromHex("#FFB52E7A"), light, 12, 6, new Thickness(2)),
                Box(Color.FromHex("#FFFFFF0A"), Color.FromHex("#FFFFFF28"), 12, 6)),
            Caption(StyleClassAccentButtonTerminalBlackM, Color.FromHex("#FFE7B0")),
            E<Button>().Class(StyleClassAccentButtonTerminalBlackM).PseudoHovered()
                .ParentOf(E<Label>()).FontColor(Color.White),

            .. States<ContainerButton>(StyleClassJobButtonTerminalBlackM,
                Box(field, fieldEdge, 10, 4),
                Box(TerminalGreenDim.WithAlpha(0.25f), TerminalGreen, 10, 4),
                Box(TerminalGreenDim.WithAlpha(0.5f), TerminalGreen, 10, 4, new Thickness(2)),
                Box(TerminalBlack.WithAlpha(0.72f), disabled, 10, 4)),

            .. States<ContainerButton>(StyleClassFlatButtonTerminalBlackM,
                Box(Color.FromHex("#FFB52E06"), null, 12, 5),
                Box(Color.FromHex("#FFB52E2C"), TerminalGreen, 12, 5, new Thickness(3, 0, 0, 0)),
                Box(Color.FromHex("#FFB52E48"), TerminalGreen, 12, 5, new Thickness(0, 0, 0, 2)),
                Box(Color.FromHex("#FFFFFF08"), null, 12, 5)),
            Caption(StyleClassFlatButtonTerminalBlackM, TerminalGreen),

            .. States<ContainerButton>(StyleClassActionButtonTerminalBlackM,
                Box(Color.FromHex("#FFB52E1E"), Color.FromHex("#FFB52E80"), 16, 8),
                Box(Color.FromHex("#FFB52E88"), light, 16, 8, new Thickness(2)),
                Box(Color.FromHex("#2FBF5A66"), Color.FromHex("#4DFF88"), 16, 8, new Thickness(2)),
                Box(Color.FromHex("#FFFFFF0A"), Color.FromHex("#FFFFFF28"), 16, 8)),
            Caption(StyleClassActionButtonTerminalBlackM, Color.FromHex("#FFF1CC")),

            E<TabContainer>().Class(StyleClassTabContainerTerminalBlackM)
                .Prop(TabContainer.StylePropertyPanelStyleBox, Box(TerminalBlack.WithAlpha(0.62f), edge))
                .Prop(TabContainer.StylePropertyTabStyleBox, Box(Color.FromHex("#49300F"), TerminalGreen, 8, 3))
                .Prop(TabContainer.StylePropertyTabStyleBoxInactive, Box(Color.FromHex("#19120A"), TerminalGreenDim, 8, 3))
                .Prop(TabContainer.stylePropertyTabFontColor, Color.FromHex("#FFD166"))
                .Prop(TabContainer.StylePropertyTabFontColorInactive, Color.FromHex("#D0B987")),
            E<ItemList>().Class(StyleClassItemListTerminalBlackM)
                .Prop(ItemList.StylePropertyBackground, Box(TerminalBlack.WithAlpha(0.72f), edge))
                .Prop(ItemList.StylePropertyItemBackground, Item(Color.Transparent))
                .Prop(ItemList.StylePropertyDisabledItemBackground, Item(new Color(0.1f, 0.1f, 0.1f, 0.35f)))
                .Prop(ItemList.StylePropertySelectedItemBackground, Item(TerminalGreenDim.WithAlpha(0.55f), TerminalGreen)),
            E<Slider>().Class(StyleClassSliderTerminalBlackM)
                .Prop(Slider.StylePropertyBackground, Box(field, fieldEdge, vertical: 7))
                .Prop(Slider.StylePropertyForeground, Box(Color.Transparent))
                .Prop(Slider.StylePropertyFill, Box(TerminalGreenDim.WithAlpha(0.65f)))
                .Prop(Slider.StylePropertyGrabber, Box(TerminalGreen, null, 5, 9)),
            E<LineEdit>().Class(StyleClassLineEditTerminalBlackM)
                .Prop(LineEdit.StylePropertyStyleBox, Box(field, fieldEdge, 6, 3)),
        ];
    }

    private static StyleRule[] States<TButton>(
        string name,
        StyleBox normal,
        StyleBox hovered,
        StyleBox pressed,
        StyleBox disabled) where TButton : ContainerButton
    {
        return
        [
            E<TButton>().Class(name).PseudoNormal().Box(normal),
            E<TButton>().Class(name).PseudoHovered().Box(hovered),
            E<TButton>().Class(name).PseudoPressed().Box(pressed),
            E<TButton>().Class(name).PseudoDisabled().Box(disabled),
            E<ContainerButton>().Class(name, ContainerButton.StyleClassButton).PseudoNormal().Modulate(Color.FromHex("#3C4350")),
            E<ContainerButton>().Class(name, ContainerButton.StyleClassButton).PseudoHovered().Modulate(Color.FromHex("#4E5768")),
            E<ContainerButton>().Class(name, ContainerButton.StyleClassButton).PseudoPressed().Modulate(Color.FromHex("#2A2F38")),
            E<ContainerButton>().Class(name, ContainerButton.StyleClassButton).PseudoDisabled().Modulate(Color.FromHex("#26282E")),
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
