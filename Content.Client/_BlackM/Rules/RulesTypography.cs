using Content.Client._BlackM.Lobby.Terminal;
using Content.Client.Guidebook.Richtext;
using Content.Client.UserInterface.Controls;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Rules;

internal sealed class BlackMRulesTypography
{
    private const string SectionStyle = "BlackMRulesSection";
    private const string IntroductionStyle = "BlackMRulesIntroduction";
    public static readonly Color Emphasis = LobbyPalette.Accent;

    private readonly Stylesheet _documentStyles;
    private readonly VectorFont _linkFont;
    public readonly VectorFont Title;
    public readonly VectorFont Action;
    public readonly VectorFont Interface;

    public BlackMRulesTypography(IResourceCache resources)
    {
        var regular = resources.GetResource<FontResource>("/Fonts/_BlackM/Rules/IBMPlexSans-Regular.ttf");
        var semibold = resources.GetResource<FontResource>("/Fonts/_BlackM/Rules/IBMPlexSans-SemiBold.ttf");

        Title = new VectorFont(semibold, 32);
        Action = new VectorFont(semibold, 15);
        Interface = new VectorFont(regular, 12);
        var body = new VectorFont(regular, 14);
        var section = new VectorFont(semibold, 16);
        _linkFont = new VectorFont(semibold, 16);

        _documentStyles = new Stylesheet(
        [
            StylesheetHelpers.Element<RichTextLabel>().Prop(Label.StylePropertyFont, body),
            StylesheetHelpers.Element<RichTextLabel>().Class(SectionStyle).Prop(Label.StylePropertyFont, section),
            StylesheetHelpers.Element<RichTextLabel>().Class(IntroductionStyle).Prop(Label.StylePropertyFont, Action),
            StylesheetHelpers.Element<Label>().Prop(Label.StylePropertyFont, body).Prop(Label.StylePropertyFontColor, Emphasis),
            StylesheetHelpers.Element<TextLinkLabel>().Prop(Label.StylePropertyFont, _linkFont),
        ]);
    }

    public void Format(Document document, bool showIntroduction)
    {
        document.Stylesheet = _documentStyles;

        for (var i = 0; i < document.ChildCount; i++)
        {
            var child = document.GetChild(i);
            if (child is Label { Text: { Length: > 0 } text } heading)
            {
                if (i == 0 && !showIntroduction)
                {
                    heading.Orphan();
                    i--;
                    continue;
                }

                var header = new RichTextLabel
                {
                    LineHeightScale = 1.10f,
                    HorizontalExpand = true,
                    Margin = new Thickness(0, i == 0 ? 0 : 7, 0, 5),
                    StyleClasses = { i == 0 ? IntroductionStyle : SectionStyle },
                };
                header.SetMessage(text, Emphasis);
                heading.Orphan();
                document.AddChild(header);
                header.SetPositionInParent(i);
            }
            else if (child is RichTextLabel paragraph)
            {
                FormatParagraph(paragraph, 10);
            }
            else if (child is BoxContainer { ChildCount: 2 } listItem &&
                     listItem.GetChild(0) is Label { Text: "  › " } &&
                     listItem.GetChild(1) is RichTextLabel bulletText)
            {
                FormatParagraph(bulletText, 7);
            }
        }
    }

    private void FormatParagraph(RichTextLabel paragraph, float gap)
    {
        paragraph.LineHeightScale = 1.12f;
        paragraph.Margin = new Thickness(0, 0, 0, gap);
        if (paragraph.GetFormattedMessage() is { } original)
        {
            var monochrome = new FormattedMessage(original.Count);
            foreach (var node in original)
            {
                if (!node.Closing && node.Name == "color")
                {
                    var color = node.Value.ColorValue == Color.White ? LobbyPalette.Text : Emphasis;
                    monochrome.PushTag(new MarkupNode(node.Name, new MarkupParameter(color), node.Attributes));
                }
                else
                {
                    monochrome.PushTag(node);
                }
            }

            paragraph.SetMessage(monochrome, tagsAllowed: null, defaultColor: LobbyPalette.Text);
        }

        foreach (var control in paragraph.Controls)
        {
            if (control is not TextLinkLabel { LinkString: not null } link)
                continue;

            link.LinkColor = LobbyPalette.Text;
            link.FontColorOverride = LobbyPalette.Text;
            link.FontOverride = _linkFont;
            link.OnMouseEntered += _ => link.FontColorOverride = Color.White;
            link.OnMouseExited += _ => link.FontColorOverride = LobbyPalette.Text;
        }
    }
}
