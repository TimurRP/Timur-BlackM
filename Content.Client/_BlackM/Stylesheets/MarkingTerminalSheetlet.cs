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
        var accent = LobbyPalette.Accent;
        var edge = LobbyPalette.Border;
        var text = LobbyPalette.Text;

        StyleRule RowButton(string state, Color background, Color border)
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
                .Prop(TabContainer.StylePropertyPanelStyleBox, Field(LobbyPalette.Panel, LobbyPalette.Border, 2, 2))
                .Prop(TabContainer.StylePropertyTabStyleBox, Field(LobbyPalette.Selected, accent, 6, 4))
                .Prop(TabContainer.StylePropertyTabStyleBoxInactive, Field(LobbyPalette.Field, edge, 6, 4))
                .Prop(TabContainer.stylePropertyTabFontColor, text)
                .Prop(TabContainer.StylePropertyTabFontColorInactive, LobbyPalette.Muted),
            E<LineEdit>().Class(Editor, StyleNano.StyleClassLineEditTerminalBlackM)
                .Prop(LineEdit.StylePropertyStyleBox, Field(LobbyPalette.Field, edge, 9, 5))
                .Prop(LineEdit.StylePropertyCursorColor, accent)
                .Prop(LineEdit.StylePropertySelectionColor, edge.WithAlpha(0.8f))
                .Font(font)
                .FontColor(text),
            E<LineEdit>().Class(Editor).Pseudo(LineEdit.StylePseudoClassPlaceholder)
                .FontColor(LobbyPalette.Muted),
            E<PanelContainer>().Class(Preview)
                .Panel(Field(LobbyPalette.Raised, edge, 0, 0)),
            RowButton(ContainerButton.StylePseudoClassNormal, LobbyPalette.Field, edge),
            RowButton(ContainerButton.StylePseudoClassHover, LobbyPalette.Hover, accent),
            RowButton(ContainerButton.StylePseudoClassPressed, LobbyPalette.Selected, accent),
            RowButton(ContainerButton.StylePseudoClassDisabled, LobbyPalette.Panel, LobbyPalette.Border),
        ];
    }

    private static StyleBoxFlat Field(Color background, Color border, int x, int y)
    {
        return new StyleBoxFlat(background)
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
