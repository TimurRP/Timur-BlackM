using Content.Shared._BlackM.EngineeringBreakdown;
using Content.Shared.Ghost.Components;

namespace Content.Client._BlackM.EngineeringBreakdown;

public sealed partial class RepairNavigatorSystem : EntitySystem
{
    internal bool TryGetMarkers(EntityUid entity, out IReadOnlyList<RepairMarker> markers)
    {
        if (!HasComp<GhostComponent>(entity) && TryComp<RepairNavigatorComponent>(entity, out var nav) &&
            nav.Markers.Count > 0)
        {
            markers = nav.Markers;
            return true;
        }

        markers = Array.Empty<RepairMarker>();
        return false;
    }
}
