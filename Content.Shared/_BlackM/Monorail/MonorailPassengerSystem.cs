using System.Numerics;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Throwing;
using Robust.Shared.Containers;

namespace Content.Shared._BlackM.Monorail;

public sealed partial class MonorailPassengerSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TransformComponent, DroppedEvent>(OnDropped);
        SubscribeLocalEvent<ItemComponent, ThrownEvent>(OnThrown);
    }

    public Entity<MonorailCarComponent>? GetRiddenCar(EntityUid rider)
    {
        var parent = Transform(rider).ParentUid;
        if (HasComp<MonorailSeatComponent>(parent))
            parent = Transform(parent).ParentUid;

        return TryComp<MonorailCarComponent>(parent, out var car) ? (parent, car) : null;
    }

    private void OnDropped(EntityUid uid, TransformComponent xform, DroppedEvent args)
    {
        if (HasComp<ItemComponent>(uid))
            AttachReleasedItem(uid, xform, args.User, true);
    }

    private void OnThrown(EntityUid uid, ItemComponent item, ref ThrownEvent args)
    {
        if (args.User is { } user)
            AttachReleasedItem(uid, Transform(uid), user, false);
    }

    private void AttachReleasedItem(EntityUid uid, TransformComponent xform, EntityUid user, bool drop)
    {
        if (TerminatingOrDeleted(uid) || TerminatingOrDeleted(user) || xform.Anchored ||
            GetRiddenCar(user) is not { } car || !car.Comp.CarryItems ||
            xform.MapUid == null || xform.MapUid != Transform(car.Owner).MapUid ||
            _containers.IsEntityOrParentInContainer(uid, xform: xform))
            return;

        var parent = xform.ParentUid;
        if (parent != xform.GridUid && parent != xform.MapUid && parent != car.Owner &&
            (!HasComp<MonorailSeatComponent>(parent) || Transform(parent).ParentUid != car.Owner))
            return;

        var pos = _xform.WithEntityId(xform.Coordinates, car.Owner).Position;
        var ext = car.Comp.FloorHalfExtents;
        if (MathF.Abs(pos.X) > ext.X || MathF.Abs(pos.Y) > ext.Y)
        {
            if (!drop || !car.Comp.Moving)
                return;

            ext = Vector2.Max(Vector2.Zero, ext - new Vector2(0.02f));
            pos = Vector2.Clamp(pos, -ext, ext);
        }

        _xform.SetParent(uid, xform, car.Owner);
        _xform.SetLocalPosition(uid, pos, xform);
    }
}
