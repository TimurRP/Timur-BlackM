namespace Content.Client._BlackM.Lobby.Terminal;

public static class LobbyPalette
{
    public static readonly Color Background = Color.Black;
    public static readonly Color Panel = Color.FromHex("#0F0F0F");
    public static readonly Color Raised = Color.FromHex("#191919");
    public static readonly Color Field = Color.FromHex("#242424");
    public static readonly Color Hover = Color.FromHex("#383838");
    public static readonly Color Selected = Color.FromHex("#2D2D2D");
    public static readonly Color Text = Color.FromHex("#EDEDED");
    public static readonly Color Muted = Color.FromHex("#B7B7B7");
    public static readonly Color DisabledText = Color.FromHex("#999999");
    public static readonly Color Accent = Color.FromHex("#FAFAFA");
    public static readonly Color OnAccent = Background;
    public static readonly Color Border = Color.FromHex("#474747");
    public static readonly Color StrongBorder = Color.FromHex("#818181");
    public static readonly Color Focus = Text;
    public static readonly Color HairPaper = Color.FromHex("#383838");
    public static readonly Color HairAlternating = Color.FromHex("#444444");
    public static readonly Color Grid = Accent.WithAlpha(0.2f);
    public static readonly Color Danger = Color.FromHex("#D9776B");
    public static readonly Color Success = Color.FromHex("#7FD38F");
    public static readonly Color Warning = Color.FromHex("#DEAA78");
    public static readonly Color Info = Color.FromHex("#7FA6D9");
    public static readonly Color Line = Border.WithAlpha(0.72f);
    public static readonly Color Veil = Background.WithAlpha(0.18f);
    public static readonly Color PanelOverlay = Panel.WithAlpha(0.91f);
}
