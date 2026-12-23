using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Chat;

internal sealed class ChatTypography
{
    private const int Size = 12;
    private readonly Font _regular;
    private readonly Font _semibold;

    public ChatTypography(IResourceCache resources, Font fallback)
    {
        _regular = new StackedFont(new VectorFont(resources.GetResource<FontResource>(
            "/Fonts/_BlackM/Rules/IBMPlexSans-Regular.ttf"), Size), fallback);
        _semibold = new StackedFont(new VectorFont(resources.GetResource<FontResource>(
            "/Fonts/_BlackM/Rules/IBMPlexSans-SemiBold.ttf"), Size), fallback);
    }

    public Stylesheet Extend(Stylesheet? original) => new(
    [
        .. original?.Rules ?? [],
        StylesheetHelpers.Element<OutputPanel>().Prop(Label.StylePropertyFont, _regular),
        StylesheetHelpers.Element<RichTextLabel>().Prop(Label.StylePropertyFont, _regular),
        StylesheetHelpers.Element<HistoryLineEdit>().Class(ChatInputBox.StyleClassChatLineEdit)
            .Prop(Label.StylePropertyFont, _regular),
        StylesheetHelpers.Element<Label>().Prop(Label.StylePropertyFont, _regular),
        StylesheetHelpers.Element<Label>().Class("ChatChannelCaption").Prop(Label.StylePropertyFont, _semibold),
    ]);

    public void ApplyLink(Control control)
    {
        if (control is TextLinkLabel link)
            link.FontOverride = link.LinkEntity.HasValue ? _semibold : _regular;
    }

    public static FormattedMessage Project(FormattedMessage original)
    {
        var result = new FormattedMessage(original.Count);
        foreach (var node in original)
        {
            if (node.Name == "italic")
                continue;

            if (node.Closing)
            {
                result.Pop();
                continue;
            }

            if (node.Name is "bold" or "bolditalic" ||
                node.Name == "font" && node.Value.StringValue is "DefaultBold" or "DefaultBoldItalic")
            {
                result.PushTag(new MarkupNode("font", new MarkupParameter("BlackMRulesEmphasis"), node.Attributes));
                continue;
            }

            result.PushTag(node);
        }
        return result;
    }
}
