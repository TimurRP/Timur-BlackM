using Content.Shared._BlackM.ZenRift;
using Content.Shared.Ghost.Components;

namespace Content.Client._BlackM.ZenRift;

public sealed partial class ZenRiftNavigatorSystem : EntitySystem
{
    internal bool TryGetMarkers(EntityUid entity, out IReadOnlyList<ZenRiftMarker> markers)
    {
        if (!HasComp<GhostComponent>(entity) && TryComp<ZenRiftNavigatorComponent>(entity, out var nav) &&
            nav.Markers.Count > 0)
        {
            markers = nav.Markers;
            return true;
        }

        markers = Array.Empty<ZenRiftMarker>();
        return false;
    }
}
