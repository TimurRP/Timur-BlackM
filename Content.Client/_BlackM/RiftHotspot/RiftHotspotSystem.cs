using Robust.Client.Graphics;

namespace Content.Client._BlackM.RiftHotspot;

public sealed partial class RiftHotspotSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    private RiftHotspotOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new RiftHotspotOverlay();
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }
}
