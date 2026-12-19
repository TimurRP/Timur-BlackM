using System.Numerics;
using Content.Server._BlackM.Elevator;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.Server._BlackM.Underground;

public enum UndergroundCargoMoveResult : byte
{
    Moved,
    Rejected,
    RolledBack,
    PartialFailure,
}

public sealed partial class UndergroundCargoSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transforms = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private BlackMElevatorSystem _elevators = default!;

    public bool TryCollect(EntityUid origin, float halfWidth, out List<EntityUid> cargo)
    {
        cargo = new List<EntityUid>();
        if (TerminatingOrDeleted(origin) || halfWidth <= 0f || halfWidth > 1.5f)
            return false;

        var marker = Transform(origin);
        if (marker.GridUid is not { } grid || marker.ParentUid != grid)
            return false;

        var children = Transform(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (child == origin || TerminatingOrDeleted(child))
                continue;

            if (TryGetBoardingPosition(child, grid, marker.LocalPosition, halfWidth, out _) &&
                _elevators.CanTransport(child))
            {
                cargo.Add(child);
                continue;
            }

            if (!TryComp<StrapComponent>(child, out var strap))
                continue;

            foreach (var rider in strap.BuckledEntities)
            {
                if (!TerminatingOrDeleted(rider) &&
                    TryGetBoardingPosition(rider, grid, marker.LocalPosition, halfWidth, out _) &&
                    _elevators.CanTransport(rider))
                {
                    cargo.Add(rider);
                }
            }
        }

        return true;
    }

    private bool TryGetBoardingPosition(EntityUid entity, EntityUid grid, Vector2 center, float halfWidth,
        out Vector2 position)
    {
        position = default;
        var xform = Transform(entity);
        if (xform.Anchored ||
            (TryComp<PhysicsComponent>(entity, out var body)
                ? body.BodyType == BodyType.Static
                : !HasComp<ItemComponent>(entity) && !HasComp<MobStateComponent>(entity)))
        {
            return false;
        }

        if (xform.ParentUid == grid)
        {
            position = xform.LocalPosition;
        }
        else if (xform.GridUid == grid &&
                 TryComp<BuckleComponent>(entity, out var buckle) &&
                 buckle.BuckledTo == xform.ParentUid)
        {
            position = Vector2.Transform(_transforms.GetWorldPosition(xform), _transforms.GetInvWorldMatrix(grid));
        }
        else
        {
            return false;
        }

        var offset = position - center;
        return MathF.Abs(offset.X) <= halfWidth && MathF.Abs(offset.Y) <= halfWidth;
    }

    public UndergroundCargoMoveResult MoveSnapshot(EntityUid origin, EntityUid destination,
        IReadOnlyCollection<EntityUid> cargo, float halfWidth)
    {
        if (TerminatingOrDeleted(origin) || TerminatingOrDeleted(destination) ||
            halfWidth <= 0f || halfWidth > 1.5f)
        {
            return UndergroundCargoMoveResult.Rejected;
        }

        var from = Transform(origin);
        var to = Transform(destination);
        if (from.GridUid is not { } sourceGrid || from.ParentUid != sourceGrid ||
            to.GridUid is not { } targetGrid || to.ParentUid != targetGrid)
        {
            return UndergroundCargoMoveResult.Rejected;
        }

        var snapshots = new Dictionary<EntityUid, Vector2>();
        foreach (var entity in cargo)
        {
            if (TerminatingOrDeleted(entity) || entity == origin || entity == destination ||
                snapshots.ContainsKey(entity) || !_elevators.CanTransport(entity))
                return UndergroundCargoMoveResult.Rejected;

            if (!TryGetBoardingPosition(entity, sourceGrid, from.LocalPosition, halfWidth, out var position))
                return UndergroundCargoMoveResult.Rejected;

            snapshots.Add(entity, position);
        }

        var moved = new List<EntityUid>();
        try
        {
            foreach (var (entity, original) in snapshots)
            {
                if (TryComp<PullableComponent>(entity, out var pulled))
                    _pulling.TryStopPull(entity, pulled);
                if (_pulling.GetPulling(entity) is { } target && TryComp<PullableComponent>(target, out var pulling))
                    _pulling.TryStopPull(target, pulling);
                if (TryComp<BuckleComponent>(entity, out var buckle) && buckle.Buckled)
                    _buckle.Unbuckle((entity, buckle), null);

                moved.Add(entity);
                var offset = original - from.LocalPosition;
                _transforms.SetCoordinates(entity, new EntityCoordinates(targetGrid, to.LocalPosition + offset));
            }

            return UndergroundCargoMoveResult.Moved;
        }
        catch (Exception e)
        {
            Log.Error($"Underground cargo transfer failed: {e}");
            var rolledBack = true;
            for (var index = moved.Count - 1; index >= 0; index--)
            {
                var entity = moved[index];
                if (TerminatingOrDeleted(entity) || TerminatingOrDeleted(sourceGrid))
                {
                    rolledBack = false;
                    continue;
                }

                try
                {
                    _transforms.SetCoordinates(entity, new EntityCoordinates(sourceGrid, snapshots[entity]));
                }
                catch (Exception rollbackError)
                {
                    Log.Error($"Underground cargo rollback failed for {ToPrettyString(entity)}: {rollbackError}");
                    rolledBack = false;
                }
            }

            return rolledBack ? UndergroundCargoMoveResult.RolledBack : UndergroundCargoMoveResult.PartialFailure;
        }
    }
}
