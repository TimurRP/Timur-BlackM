using System.Numerics;
using System.Linq;
using Content.Client.Stylesheets;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._BlackM.Lobby.Terminal;

public sealed partial class TerminalMenu : BoxContainer
{
    [Dependency] private IResourceCache _cache = default!;

    public TerminalMenu()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Horizontal;
    }

    public void ConfigureOtherEntries(params (Button Button, string Title)[] entries)
    {
        foreach (var (button, title) in entries)
        {
            button.RemoveStyleClass(ContainerButton.StyleClassButton);
            button.AddStyleClass(StyleNano.StyleClassFlatButtonTerminalBlackM);
            button.MinSize = new Vector2(112, 34);
            button.HorizontalExpand = true;
            button.ToggleMode = false;
            button.Label.Visible = false;

            foreach (var child in button.Children.ToArray())
            {
                if (child != button.Label)
                    button.RemoveChild(child);
            }

            var row = new BoxContainer
            {
                Orientation = LayoutOrientation.Horizontal,
                SeparationOverride = 6,
                HorizontalAlignment = HAlignment.Center,
                VerticalAlignment = VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            };

            row.AddChild(new Label
            {
                Text = title.ToUpperInvariant(),
                FontOverride = TerminalFonts.Bold(_cache, 13),
                FontColorOverride = StyleNano.TerminalGreen,
                VerticalAlignment = VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            });

            button.AddChild(row);
        }
    }
}
