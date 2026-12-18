using Content.Shared._BlackM.ShiftHud;
using Content.Shared.Pinpointer;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._BlackM.ShiftHud;

public sealed partial class ShiftLocationSystem : EntitySystem
{
    [Dependency] private NavMapSystem _navMap = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(0.5);
    private TimeSpan _nextUpdate;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextUpdate)
            return;

        _nextUpdate = _timing.CurTime + UpdateInterval;

        var query = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            var location = FormattedMessage.RemoveMarkupPermissive(
                _navMap.GetNearestBeaconString((uid, xform), onlyName: true));
            var component = EnsureComp<ShiftLocationComponent>(uid);
            if (component.Location == location)
                continue;

            component.Location = location;
            Dirty(uid, component);
        }
    }
}
