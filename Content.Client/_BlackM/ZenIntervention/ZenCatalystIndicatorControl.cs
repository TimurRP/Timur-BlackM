using Content.Shared._BlackM.ZenCatalyst;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;

namespace Content.Client._BlackM.ZenIntervention;

public sealed partial class ZenCatalystIndicatorControl : Control
{
    public const float DesignWidth = ZenInterventionBarControl.DesignWidth;
    public const float DesignHeight = ZenInterventionBarControl.DesignHeight;

    private static readonly Color ActiveColor = ZenInterventionPalette.Calm;
    [Dependency] private IResourceCache _resources = default!;

    private readonly Texture _icon;

    public IReadOnlyList<ZenCatalystWaveStatus> Catalysts { get; private set; } = Array.Empty<ZenCatalystWaveStatus>();
    public bool Active => Catalysts.Count > 0;

    public ZenCatalystIndicatorControl()
    {
        IoCManager.InjectDependencies(this);
        MouseFilter = MouseFilterMode.Ignore;
        _icon = _resources.GetResource<TextureResource>("/Textures/_BlackM/Interface/ZenIntervention/zen_catalyst_hud.png").Texture;
    }

    public void SetState(IReadOnlyList<ZenCatalystWaveStatus> catalysts)
    {
        Catalysts = catalysts;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var px = PixelSize;
        if (px.X <= 0 || px.Y <= 0)
            return;

        var layout = new ZenTileLayout(px);
        var tint = UserInterfaceManager.CurrentlyHovered == Parent
            ? ZenInterventionBarControl.IconHover
            : ZenInterventionBarControl.IconNormal;
        var iconColor = Active ? ActiveColor : tint;
        handle.DrawTextureRect(_icon, layout.Icon(), iconColor);
        handle.DrawRect(layout.StatusBar(), iconColor);
    }
}
