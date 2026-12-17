using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._BlackM.Fabricator;

internal sealed class BlackMFabricatorTypography
{
    internal const string RegularPath = "/Fonts/_BlackM/Rules/IBMPlexSans-Regular.ttf";
    internal const string SemiBoldPath = "/Fonts/_BlackM/Rules/IBMPlexSans-SemiBold.ttf";

    public readonly Font Body;
    public readonly Font Emphasis;
    public readonly Font Headline;
    public readonly Font Arrow;
    public readonly Stylesheet BodyText;
    public readonly Stylesheet EmphasisText;

    public BlackMFabricatorTypography(IResourceCache resources)
    {
        var regular = resources.GetResource<FontResource>(RegularPath);
        var semibold = resources.GetResource<FontResource>(SemiBoldPath);
        Body = new VectorFont(regular, 13);
        Emphasis = new VectorFont(semibold, 13);
        Headline = new VectorFont(semibold, 16);
        Arrow = new VectorFont(semibold, 23);
        BodyText = FontStyle(Body);
        EmphasisText = FontStyle(Emphasis);
    }

    private static Stylesheet FontStyle(Font font) => new(
    [
        StylesheetHelpers.Element<RichTextLabel>().Prop(Label.StylePropertyFont, font),
    ]);
}

internal static class BlackMFabricatorStyle
{
    public static readonly Color Text = Color.FromHex("#F1F3F8");
    public static readonly Color Secondary = Color.FromHex("#CFD5E0");
    public static readonly Color DisabledText = Color.FromHex("#BAC2D0");
    public static readonly Color Accent = Color.FromHex("#BBD5FF");
    public static readonly Color Warning = Color.FromHex("#FFD5A1");
    public static readonly Color Ready = Color.FromHex("#BFE5CA");

    private static readonly Color Border = Color.FromHex("#505763");
    private static readonly Color Focus = Color.FromHex("#D7E6FF");
    private static readonly Color ActiveBorder = Color.FromHex("#8BAFE5");

    public static readonly StyleBoxFlat UtilityPanel = Surface("#282B34", Border);
    public static readonly StyleBoxFlat MaterialPanel = Surface("#2C3039", Border);
    public static readonly StyleBoxFlat ResultPanel = Surface("#333C4B", Color.FromHex("#617798"));

    private static readonly StyleBoxFlat Normal = Surface("#343943", Border, 7);
    private static readonly StyleBoxFlat Hover = Surface("#404957", Color.FromHex("#798BA7"), 7);
    private static readonly StyleBoxFlat Pressed = Surface("#3A4E69", ActiveBorder, 7);
    private static readonly StyleBoxFlat Disabled = Surface("#2D3038", Color.FromHex("#464B54"), 7);
    private static readonly StyleBoxFlat Primary = Surface("#30568A", Color.FromHex("#86ACE4"), 7);
    private static readonly StyleBoxFlat PrimaryHover = Surface("#3A65A0", Color.FromHex("#B4D1FF"), 7);
    private static readonly StyleBoxFlat PrimaryPressed = Surface("#274772", ActiveBorder, 7);

    private static StyleBoxFlat Surface(string fill, Color border, int inlinePadding = 1) => new(Color.FromHex(fill))
    {
        BorderColor = border,
        BorderThickness = new Thickness(1),
        ContentMarginLeftOverride = inlinePadding,
        ContentMarginRightOverride = inlinePadding,
    };

    public static StyleBoxFlat Face(BaseButton.DrawModeEnum mode, bool primary, bool focused)
    {
        var face = (mode, primary) switch
        {
            (BaseButton.DrawModeEnum.Disabled, _) => Disabled,
            (BaseButton.DrawModeEnum.Pressed, true) => PrimaryPressed,
            (BaseButton.DrawModeEnum.Hover, true) => PrimaryHover,
            (_, true) => Primary,
            (BaseButton.DrawModeEnum.Pressed, _) => Pressed,
            (BaseButton.DrawModeEnum.Hover, _) => Hover,
            _ => Normal,
        };
        return focused && mode != BaseButton.DrawModeEnum.Disabled
            ? new StyleBoxFlat(face) { BorderColor = Focus }
            : face;
    }
}

internal sealed class BlackMFabricatorButton : Button
{
    private readonly bool _primary;
    private bool _focused;

    public BlackMFabricatorButton(Font font, bool primary = false)
    {
        _primary = primary;
        CanKeyboardFocus = true;
        KeyboardFocusOnClick = true;
        ModulateSelfOverride = Color.White;
        Label.FontOverride = font;
        DrawModeChanged();
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        StyleBoxOverride = BlackMFabricatorStyle.Face(DrawMode, _primary, _focused);
        if (Label != null)
            Label.FontColorOverride = Disabled ? BlackMFabricatorStyle.DisabledText : BlackMFabricatorStyle.Text;
    }

    protected override void KeyboardFocusEntered()
    {
        base.KeyboardFocusEntered();
        _focused = true;
        DrawModeChanged();
    }

    protected override void KeyboardFocusExited()
    {
        base.KeyboardFocusExited();
        _focused = false;
        DrawModeChanged();
    }
}

internal sealed class BlackMFabricatorTile : ContainerButton
{
    private bool _focused;

    public BlackMFabricatorTile()
    {
        CanKeyboardFocus = true;
        KeyboardFocusOnClick = true;
        ModulateSelfOverride = Color.White;
        DrawModeChanged();
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        StyleBoxOverride = BlackMFabricatorStyle.Face(DrawMode, false, _focused);
    }

    protected override void KeyboardFocusEntered()
    {
        base.KeyboardFocusEntered();
        _focused = true;
        DrawModeChanged();
    }

    protected override void KeyboardFocusExited()
    {
        base.KeyboardFocusExited();
        _focused = false;
        DrawModeChanged();
    }
}
