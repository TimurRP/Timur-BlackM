using Robust.Shared.Map;

namespace Content.Shared.Fluids;

// BlackM
[ByRefEvent]
public record struct AbsorbentFloorMopEvent(EntityUid User, EntityUid? Target, EntityCoordinates Coordinates, bool Handled = false);
