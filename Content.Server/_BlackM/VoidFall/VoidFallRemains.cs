using System.Numerics;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Shared._BlackM.VoidFall;
using Content.Shared.Body;
using Content.Shared.Clothing.Components;
using Content.Shared.Buckle.Components;
using Content.Shared.Destructible;
using Content.Shared.Ghost.Components;
using Content.Shared.Gibbing;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Zombies;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.Server._BlackM.VoidFall;

public sealed partial class BlackMVoidFallSystem
{
    private static readonly TimeSpan RestingLifetime = TimeSpan.FromSeconds(60);
    private static readonly Vector2[] SegmentOffsets =
    {
        new(0.30f, 0.43f),
        new(-0.50f, 0.19f),
        new(0.56f, 0.07f),
        new(-0.29f, -0.50f),
        new(0.29f, -0.56f),
        new(-0.02f, 0.01f),
    };

    [Dependency] private SharedDestructibleSystem _destructible = default!;
    [Dependency] private BodySystem _bodies = default!;
    [Dependency] private DetachableOrganSystem _detachable = default!;
    [Dependency] private GibbingSystem _gibbing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private GhostSystem _ghost = default!;

    private void Settle(EntityUid uid, BlackMVoidFallingComponent comp)
    {
        var now = _timing.CurTime;
        if (!comp.LooseItem && TryComp<MobStateComponent>(uid, out var state))
        {
            if (!_mobState.HasState(uid, MobState.Dead, state) || !_destructible.CanDestroy(uid))
            {
                RemComp<BlackMVoidFallingComponent>(uid);
                _overVoid[uid] = (comp.SourceMap, null);
                return;
            }
            if (!StillFalling(uid, comp) || SplitAtImpact(uid, comp, state, now))
                return;
        }

        if (StillFalling(uid, comp))
            BeginResting(uid, comp, _transform.GetMapCoordinates(uid), now);
    }

    private bool StillFalling(EntityUid uid, BlackMVoidFallingComponent fall) =>
        IsLive(uid) && TryComp<BlackMVoidFallingComponent>(uid, out var current) &&
        ReferenceEquals(fall, current) && !fall.Resting && _xforms.TryComp(uid, out var xform) &&
        TryComp<PhysicsComponent>(uid, out var body) && CanKeepFalling(uid, fall, xform, body);

    private bool SplitAtImpact(EntityUid uid, BlackMVoidFallingComponent fall, MobStateComponent state, TimeSpan now)
    {
        if (fall.SourceMap is not { } map)
            return false;

        var origin = _transform.GetMapCoordinates(uid);
        var gear = new HashSet<EntityUid>();
        foreach (var item in _inventory.GetHandOrInventoryEntities((uid, null, null)))
        {
            if (IsRealDebris(item))
                gear.Add(item);
        }

        var parts = new List<(EntityUid Organ, int Slot)>();
        foreach (var organ in _bodies.EnumerateOrgans<DetachableOrganComponent>(uid))
        {
            var slot = organ.Comp1.Category?.Id switch
            {
                "Head" => 0,
                "ArmLeft" => 1,
                "ArmRight" => 2,
                "LegLeft" => 3,
                "LegRight" => 4,
                "Torso" => 5,
                _ => -1,
            };
            if (slot >= 0)
                parts.Add((organ.Owner, slot));
        }

        parts.Sort(static (left, right) => left.Slot.CompareTo(right.Slot));

        fall.Splitting = true;
        try
        {
            RemComp<ZombifyOnDeathComponent>(uid);
            RemComp<PendingZombieComponent>(uid);
            RemComp<TransferMindOnGibComponent>(uid);
            _mobState.ChangeMobState(uid, MobState.Dead, state);
            if (!StillFalling(uid, fall) || state.CurrentState != MobState.Dead)
                return true;

            MoveMindToGhost(uid);
            if (!StillFalling(uid, fall))
                return true;

            if (TryComp<MobThresholdsComponent>(uid, out var thresholds))
            {
                fall.RestoreAllowRevives = thresholds.AllowRevives;
                if (thresholds.AllowRevives)
                    _thresholds.SetAllowRevives(uid, false, thresholds);
                else
                    _thresholds.VerifyThresholds(uid, thresholds, state);
            }

            foreach (var (organ, slot) in parts)
            {
                if (!StillFalling(uid, fall))
                    return true;
                if (IsLive(organ) && TryComp<OrganComponent>(organ, out var organComp) && organComp.Body == uid &&
                    _detachable.Detach(organ) is { } detached)
                    PlaceImpactDebris(uid, detached, map, origin, SegmentOffsets[slot], now, slot == SegmentOffsets.Length - 1);
            }

            if (!StillFalling(uid, fall))
                return true;
            gear.UnionWith(_gibbing.Gib(uid, dropGiblets: false));
            if (IsLive(uid))
                return false;
            var scatter = 0;
            foreach (var item in gear)
            {
                if (!IsRealDebris(item))
                    continue;

                var angle = new Angle(0.61d + scatter * 2.39996322972865d);
                var offset = angle.ToVec() * (0.70f + scatter % 4 * 0.105f);
                PlaceImpactDebris(uid, item, map, origin, offset, now);
                scatter++;
            }

            return EntityManager.IsQueuedForDeletion(uid) || TerminatingOrDeleted(uid);
        }
        finally
        {
            fall.Splitting = false;
        }
    }

    private bool IsRealDebris(EntityUid uid) =>
        !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid) &&
        !HasComp<AttachedClothingComponent>(uid) && !HasComp<VirtualItemComponent>(uid);

    private void MoveMindToGhost(EntityUid uid)
    {
        if (!_mind.TryGetMind(uid, out var mindId, out var mind))
            return;

        if (mind.CurrentEntity is { } ghost && ghost != uid && TryComp<GhostComponent>(ghost, out var ghostComp))
        {
            _ghost.SetCanReturnToBody((ghost, ghostComp), false);
            _mind.TransferTo(mindId, ghost, mind: mind);
            return;
        }

        _ghost.SpawnGhost((mindId, mind), uid, canReturn: false);
    }

    private void PlaceImpactDebris(EntityUid source, EntityUid uid, EntityUid map, MapCoordinates origin,
        Vector2 offset, TimeSpan now, bool impactCue = false)
    {
        if (source == uid || !IsLive(map) || !IsRealDebris(uid) || !_xforms.TryComp(uid, out var xform))
            return;

        if (xform.MapUid != map)
            return;

        var position = origin;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var candidate = new MapCoordinates(origin.Position + offset, origin.MapId);
            if (!_map.TryFindGridAt(candidate, out var gridUid, out var grid) ||
                !HasFloor(gridUid, grid,
                    _map.CoordinatesToTile(gridUid, grid, _transform.ToCoordinates(gridUid, candidate))))
            {
                position = candidate;
                break;
            }

            offset *= 0.56f;
        }

        var coordinates = _transform.ToCoordinates(map, position);
        if (_container.TryGetContainingContainer(uid, out var container))
        {
            if (container.Owner != source ||
                !_container.Remove(uid, container, force: true, destination: coordinates))
                return;
        }
        else
        {
            _transform.SetCoordinates(uid, coordinates);
        }

        if (!IsLive(uid) || !IsLive(map) || xform.MapUid != map || xform.Coordinates != coordinates ||
            xform.Anchored || _container.IsEntityOrParentInContainer(uid) ||
            HasComp<BlackMVoidFallingComponent>(uid))
            return;

        var comp = EnsureComp<BlackMVoidFallingComponent>(uid);
        comp.SourceMap = map;
        comp.EndTime = now;
        comp.LooseItem = true;
        comp.ImpactDebris = true;
        comp.ImpactCue = impactCue;
        comp.ImpactOffset = position.Position - origin.Position;
        BeginResting(uid, comp, position, now);
    }

    private void BeginResting(EntityUid uid, BlackMVoidFallingComponent comp, MapCoordinates position, TimeSpan now)
    {
        comp.RestingLocation = position;
        comp.Resting = true;
        comp.RestingExpiresAt = now + RestingLifetime;
        Dirty(uid, comp);
        _overVoid.Remove(uid);
        _ui.CloseUis(uid);

        if (!IsLive(uid) || !TryComp<BlackMVoidFallingComponent>(uid, out var active) ||
            !ReferenceEquals(active, comp) || !TryComp<PhysicsComponent>(uid, out var body))
            return;

        comp.PreviousBodyType = body.BodyType;
        comp.PreviouslyCollidable = body.CanCollide;
        if (TryComp<CollisionWakeComponent>(uid, out var wake) && wake.Enabled)
        {
            comp.RestoreCollisionWake = true;
            _collisionWake.SetEnabled(uid, false, wake);
        }

        _joints.ClearJoints(uid);
        _physics.SetCanCollide(uid, false, body: body);
        _physics.SetBodyType(uid, BodyType.Static, body: body);
    }

    private void ExpireResting(EntityUid uid, TimeSpan now)
    {
        if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid) ||
            !TryComp<BlackMVoidFallingComponent>(uid, out var comp) || !comp.Resting ||
            comp.RestingExpiresAt is not { } expiry || expiry > now || Paused(uid))
            return;

        if (!StillInVoid(uid, comp))
        {
            _releaseResting.Add(uid);
            return;
        }

        QueueDel(uid);
    }

    private bool StillInVoid(EntityUid uid, BlackMVoidFallingComponent comp)
    {
        if (!IsLive(uid) || !_xforms.TryComp(uid, out var xform) || xform.Anchored ||
            xform.MapUid != comp.SourceMap || !IsVoidMap(xform.MapUid) ||
            _container.IsEntityOrParentInContainer(uid) ||
            TryComp<BuckleComponent>(uid, out var buckle) && buckle.Buckled ||
            !comp.LooseItem && TryComp<MobStateComponent>(uid, out var state) && state.CurrentState != MobState.Dead)
            return false;

        var actual = _transform.GetMapCoordinates(uid, xform);
        return actual.MapId == comp.RestingLocation.MapId &&
            Vector2.DistanceSquared(actual.Position, comp.RestingLocation.Position) <= 0.0004f &&
            !IsSupported(uid, xform, remember: false);
    }
}