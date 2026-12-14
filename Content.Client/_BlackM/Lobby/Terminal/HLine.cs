using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._BlackM.Lobby.Terminal;

public sealed class HLine : PanelContainer
{
    private readonly StyleBoxFlat _style = new();

    public Color Color
    {
        get => _style.BackgroundColor;
        set => _style.BackgroundColor = value;
    }

    public float Thickness
    {
        get => _style.ContentMarginTopOverride ?? 0f;
        set => _style.ContentMarginTopOverride = value;
    }

    public HLine()
    {
        PanelOverride = _style;
    }
}
