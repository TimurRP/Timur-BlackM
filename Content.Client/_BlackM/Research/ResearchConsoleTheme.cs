using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Palette;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client._BlackM.Research;

internal static class BlackMResearchConsoleTheme
{
    private const string RegularPath = "/Fonts/_BlackM/Rules/IBMPlexSans-Regular.ttf";
    private const string SemiboldPath = "/Fonts/_BlackM/Rules/IBMPlexSans-SemiBold.ttf";

    internal static readonly Color Text = Color.White;
    internal static readonly Color Muted = Color.DarkGray;
    internal static readonly Color AccentText = Palettes.Gold.Text;

    private static readonly Dictionary<(FontResource Resource, int Size), Font> Fonts = new();

    internal static Font Font(int size = 13, bool semibold = false)
    {
        var cache = IoCManager.Resolve<IResourceCache>();
        var resource = cache.GetResource<FontResource>(semibold ? SemiboldPath : RegularPath);
        var key = (resource, size);
        if (!Fonts.TryGetValue(key, out var font))
        {
            font = new VectorFont(resource, size);
            Fonts.Add(key, font);
        }

        return font;
    }

    internal static Label Apply(Label label, int size = 13, bool semibold = false, Color? color = null)
    {
        label.FontOverride = Font(size, semibold);
        if (color is { } value)
            label.FontColorOverride = value;
        return label;
    }
}

internal sealed class BlackMResearchButton : Button
{
    public BlackMResearchButton(bool primary = false, Color? accent = null)
    {
        AddStyleClass(StyleClass.ButtonSquare);
        CanKeyboardFocus = true;
        KeyboardFocusOnClick = true;
        MinHeight = 34;
        BlackMResearchConsoleTheme.Apply(Label, 13, primary);
    }
}

internal sealed class BlackMResearchRowButton : ContainerButton
{
    internal bool Selected
    {
        get => Pressed;
        set => Pressed = value;
    }

    public BlackMResearchRowButton(Color? accent = null)
    {
        AddStyleClass(StyleClassButton);
        AddStyleClass(StyleClass.ButtonSquare);
        CanKeyboardFocus = true;
        KeyboardFocusOnClick = true;
    }
}

internal sealed class BlackMResearchOptionButton : OptionButton
{
    public BlackMResearchOptionButton()
    {
        AddStyleClass(StyleClass.ButtonSquare);
        OptionStyleClasses.Add(StyleClass.ButtonSquare);
        CanKeyboardFocus = true;
        KeyboardFocusOnClick = true;
        MinHeight = 34;

        foreach (var child in Children)
        {
            if (child is not BoxContainer box)
                continue;

            foreach (var item in box.Children)
            {
                if (item is Label label)
                    BlackMResearchConsoleTheme.Apply(label, 12);
            }
        }
    }

    public override void ButtonOverride(Button button)
    {
        button.MinHeight = 30;
        BlackMResearchConsoleTheme.Apply(button.Label, 12);
    }
}

internal sealed class BlackMResearchSearch : LineEdit
{
    public BlackMResearchSearch()
    {
        MinHeight = 34;
        SelectAllOnFocus = true;
    }
}
