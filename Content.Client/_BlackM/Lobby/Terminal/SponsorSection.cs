using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Lobby.Terminal;

public sealed class SponsorSection : BoxContainer
{
    private readonly Label _title = new()
    {
        Text = Loc.GetString("blackm-sponsor-section-title"),
        FontColorOverride = LobbyPalette.Muted,
        Margin = new Thickness(0, 4, 0, 0),
    };

    public SponsorSection()
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 6;
        AddChild(_title);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var shown = false;
        foreach (var child in Children)
        {
            if (child != _title && Shown(child))
            {
                shown = true;
                break;
            }
        }

        _title.Visible = shown;
    }

    private static bool Shown(Control control)
    {
        if (!control.Visible)
            return false;
        if (control.ChildCount == 0)
            return true;

        foreach (var child in control.Children)
        {
            if (child.Visible)
                return true;
        }

        return false;
    }
}
