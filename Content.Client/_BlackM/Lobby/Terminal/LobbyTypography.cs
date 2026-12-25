using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._BlackM.Lobby.Terminal;

internal sealed class LobbyTypography(IResourceCache resources)
{
    public const string BodyClass = "BlackMLobbyBody";
    public const string HeadingClass = "BlackMLobbyHeading";
    private const string RegularFont = "/Fonts/_BlackM/Rules/IBMPlexSans-Regular.ttf";
    private const string SemiboldFont = "/Fonts/_BlackM/Rules/IBMPlexSans-SemiBold.ttf";

    public readonly Font Body = CreateBodyFont(resources);
    public readonly Font Action = new VectorFont(resources.GetResource<FontResource>(SemiboldFont), 14);
    public readonly Font Title = new VectorFont(resources.GetResource<FontResource>(SemiboldFont), 18);

    public static Font CreateBodyFont(IResourceCache resources, int size = 14)
    {
        return new VectorFont(resources.GetResource<FontResource>(RegularFont), size);
    }

    public void Apply(Control control)
    {
        if (control is Label label)
            label.FontOverride = label.Parent is ContainerButton || label.HasStyleClass(HeadingClass) ? Action : Body;
        else if (control is RichTextLabel or OutputPanel or LineEdit or TextEdit or ItemList or TabContainer)
            control.AddStyleClass(BodyClass);

        control.OnChildAdded -= Apply;
        control.OnChildAdded += Apply;
        foreach (var child in control.Children)
            Apply(child);

        if (control is OptionButton option)
        {
            var buttonStyle = StyleNano.StyleClassButtonTerminalBlackM;
            if (!option.OptionStyleClasses.Contains(buttonStyle))
                option.OptionStyleClasses.Add(buttonStyle);

            option.OptionsScroll.Parent?.AddStyleClass(StyleNano.StyleClassOptionsTerminalBlackM);
            TerminalStyler.Apply(option.OptionsScroll);
            Apply(option.OptionsScroll);
        }
    }
}
