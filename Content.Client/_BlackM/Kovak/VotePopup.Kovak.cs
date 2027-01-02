using System.Numerics;
using Content.Client._BlackM.Kovak;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Voting.UI;

public sealed partial class VotePopup
{
    private void ConfigureKovakOptionsLayout(VoteManager.ActiveVote vote)
    {
        if (vote.Entries.Length != 2 ||
            vote.Entries[0].Text != Loc.GetString("blackm-kovak-scenario-default") ||
            vote.Entries[1].Text != Loc.GetString("blackm-kovak-scenario-canonical"))
            return;

        VoteOptionsContainer.Columns = 1;
        VoteOptionsContainer.VSeparationOverride = 6;
        Modulate = Color.White;

        for (var i = 0; i < _voteButtons.Length; i++)
            ConfigureKovakOption(_voteButtons[i], i == 1);
    }

    private static void ConfigureKovakOption(Button button, bool canonical)
    {
        button.HorizontalExpand = true;
        button.AddStyleClass(StyleNano.StyleClassButtonTerminalBlackM);
        button.ModulateSelfOverride = Color.White;

        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 12,
            Margin = new Thickness(5f, 4f, 5f, 4f),
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore
        };

        var portrait = new KovakVoteOfficerPreview(canonical)
        {
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore
        };
        var portraitFrame = new PanelContainer
        {
            SetSize = new Vector2(82f, 82f),
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.FromHex("#A6A6A6"),
                BorderColor = Color.FromHex("#EDEDED"),
                BorderThickness = new Thickness(1f)
            },
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore
        };
        portraitFrame.AddChild(portrait);
        row.AddChild(portraitFrame);

        var details = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 5,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore
        };

        button.Label.Orphan();
        button.Label.RemoveStyleClass(Button.StyleClassButton);
        button.Label.Align = Label.AlignMode.Left;
        button.Label.FontColorOverride = Color.White;
        button.Label.HorizontalExpand = true;
        button.Label.MouseFilter = MouseFilterMode.Ignore;
        details.AddChild(button.Label);

        var description = new RichTextLabel
        {
            HorizontalExpand = true,
            MaxWidth = 330f,
            MouseFilter = MouseFilterMode.Ignore
        };
        description.SetMessage(Loc.GetString(canonical
            ? "blackm-kovak-vote-canonical-description"
            : "blackm-kovak-vote-default-description"), Color.White);
        details.AddChild(description);

        row.AddChild(details);
        button.AddChild(row);
    }
}
