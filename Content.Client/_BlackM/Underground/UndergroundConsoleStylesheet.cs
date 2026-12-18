using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using static Robust.Client.UserInterface.StylesheetHelpers;

namespace Content.Client._BlackM.Underground;

internal static class UndergroundConsoleStylesheet
{
    public static readonly Color Ink = Color.FromHex("#e8e4d5");
    public static readonly Color Muted = Color.FromHex("#aaa9a3");
    public static readonly Color Amber = Color.FromHex("#ebbb63");
    public static readonly Color Blue = Color.FromHex("#c8c7c0");

    public static readonly Color ConsoleInk = Color.FromHex("#D6D6DA");
    public static readonly Color ConsoleMuted = Color.FromHex("#A8A8B0");
    public static readonly Color Accent = Color.FromHex("#E2E2E6");

    public static Stylesheet Create(IResourceCache resources, bool forConsole = false)
    {
        var body = new VectorFont(resources.GetResource<FontResource>("/Fonts/_BlackM/Tektur-Regular.ttf"), 12);
        var heading = new VectorFont(resources.GetResource<FontResource>("/Fonts/_BlackM/Tektur-Bold.ttf"), 16);
        var ink = forConsole ? ConsoleInk : Ink;
        var primary = forConsole ? Box("#43434B", "#90909A", 9) : Box("#876034", "#e5b866", 9);
        var hover = forConsole ? Box("#505059", "#D6D6DA", 9) : Box("#a8793e", "#f5d193", 9);
        var pressed = forConsole ? Box("#34343A", "#E2E2E6", 9) : Box("#b78745", "#f5d193", 9);
        var disabled = Box("#303030", "#505050", 9);

        return new Stylesheet(new StyleRule[]
        {
            Element<Label>().Prop("font", body).Prop("font-color", ink),
            Element<Label>().Class("UndergroundHeading").Prop("font", heading),
            Element<RichTextLabel>().Prop("font", body).Prop("font-color", ink),
            Element<RichTextLabel>().Class("UndergroundHeading").Prop("font", heading),
            Element<ContainerButton>().Class("ContractCard").Prop("stylebox", Box("#2C2C30", "#3E3E44", 8)),
            Element<ContainerButton>().Class("ContractCard").Pseudo("hover").Prop("stylebox", Box("#34343A", "#8C8C94", 8)),
            Element<ContainerButton>().Class("ContractCard").Pseudo("pressed").Prop("stylebox", Box("#414149", "#E2E2E6", 8)),
            Element<ContainerButton>().Class("ContractCard").Pseudo("disabled").Prop("stylebox", Box("#242427", "#3E3E44", 8)),
            Element<ContainerButton>().Class("PrimaryAction").Prop("stylebox", primary),
            Element<ContainerButton>().Class("PrimaryAction").Pseudo("hover").Prop("stylebox", hover),
            Element<ContainerButton>().Class("PrimaryAction").Pseudo("pressed").Prop("stylebox", pressed),
            Element<ContainerButton>().Class("PrimaryAction").Pseudo("disabled").Prop("stylebox", disabled),
            Element<ContainerButton>().Class("SecondaryAction").Prop("stylebox", Box("#34343A", "#777780", 9)),
            Element<ContainerButton>().Class("SecondaryAction").Pseudo("hover").Prop("stylebox", Box("#43434B", "#A8A8B0", 9)),
            Element<ContainerButton>().Class("SecondaryAction").Pseudo("pressed").Prop("stylebox", Box("#2C2C30", "#D6D6DA", 9)),
            Element<ContainerButton>().Class("SecondaryAction").Pseudo("disabled").Prop("stylebox", disabled),
            Element<VScrollBar>().Prop(ScrollBar.StylePropertyGrabber, Grabber(Color.FromHex("#676770"))),
            Element<VScrollBar>().Pseudo(ScrollBar.StylePseudoClassHover).Prop(ScrollBar.StylePropertyGrabber, Grabber(ConsoleMuted)),
            Element<VScrollBar>().Pseudo(ScrollBar.StylePseudoClassGrabbed).Prop(ScrollBar.StylePropertyGrabber, Grabber(Accent)),
        });
    }

    private static StyleBoxFlat Grabber(Color color) => new(color)
    {
        ContentMarginLeftOverride = 10,
        ContentMarginTopOverride = 10,
    };

    private static StyleBoxFlat Box(string background, string border, int padding) => new()
    {
        BackgroundColor = Color.FromHex(background),
        BorderColor = Color.FromHex(border),
        BorderThickness = new Thickness(1),
        ContentMarginLeftOverride = padding,
        ContentMarginRightOverride = padding,
        ContentMarginTopOverride = 5,
        ContentMarginBottomOverride = 5,
    };
}
