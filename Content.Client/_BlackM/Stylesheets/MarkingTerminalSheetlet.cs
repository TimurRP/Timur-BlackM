using Content.Client._BlackM.Lobby.Terminal;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.Stylesheets;

[CommonSheetlet]
public sealed class MarkingTerminalSheetlet : Sheetlet<PalettedStylesheet>
{
    internal const string Editor = "MarkingEditorTerminalBlackM";
    internal const string Preview = "MarkingPreviewTerminalBlackM";

    public override StyleRule[] GetRules(PalettedStylesheet sheet, object config)
    {
        var font = TerminalFonts.Bold(ResCache, 11);
        var amber = StyleNano.TerminalGreen;
        var edge = StyleNano.TerminalGreenDim;
        var warmWhite = Color.FromHex("#FFE7B0");

        StyleRule RowButton(string state, string background, Color border)
        {
            return E<BoxContainer>().Class(Editor)
                .ParentOf(E<Button>().Class(StyleNano.StyleClassButtonTerminalBlackM).Pseudo(state))
                .Box(Field(background, border, 9, 4))
                .Modulate(Color.White);
        }

        return
        [
            E<TabContainer>().Class(Editor, StyleNano.StyleClassTabContainerTerminalBlackM)
                .Font(font)
                .Prop(TabContainer.StylePropertyPanelStyleBox, Field("#100C07", edge.WithAlpha(0.6f), 2, 2))
                .Prop(TabContainer.StylePropertyTabStyleBox, Field("#49300F", amber, 6, 4))
                .Prop(TabContainer.StylePropertyTabStyleBoxInactive, Field("#19120A", edge, 6, 4))
                .Prop(TabContainer.stylePropertyTabFontColor, warmWhite)
                .Prop(TabContainer.StylePropertyTabFontColorInactive, Color.FromHex("#D0B987")),
            E<LineEdit>().Class(Editor, StyleNano.StyleClassLineEditTerminalBlackM)
                .Prop(LineEdit.StylePropertyStyleBox, Field("#201507", edge, 9, 5))
                .Prop(LineEdit.StylePropertyCursorColor, amber)
                .Prop(LineEdit.StylePropertySelectionColor, edge.WithAlpha(0.8f))
                .Font(font)
                .FontColor(warmWhite),
            E<LineEdit>().Class(Editor).Pseudo(LineEdit.StylePseudoClassPlaceholder)
                .FontColor(Color.FromHex("#CCA86E")),
            E<PanelContainer>().Class(Preview)
                .Panel(Field("#322619", edge, 0, 0)),
            RowButton(ContainerButton.StylePseudoClassNormal, "#211709", edge.WithAlpha(0.76f)),
            RowButton(ContainerButton.StylePseudoClassHover, "#39250D", amber),
            RowButton(ContainerButton.StylePseudoClassPressed, "#55320D", amber),
            RowButton(ContainerButton.StylePseudoClassDisabled, "#140F09", edge.WithAlpha(0.3f)),
        ];
    }

    private static StyleBoxFlat Field(string background, Color border, int x, int y)
    {
        return new StyleBoxFlat(Color.FromHex(background))
        {
            BorderColor = border,
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = x,
            ContentMarginRightOverride = x,
            ContentMarginTopOverride = y,
            ContentMarginBottomOverride = y,
        };
    }
}
