using System.Numerics;
using Content.Shared.Friction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Controllers;
using Robust.Shared.Timing;

namespace Content.Shared._BlackM.Vehicles.Helicopter;

public sealed partial class BMHelicopterController : VirtualController
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    private const float StopEpsilonSq = 0.0025f;
    private const float TurnMinSpeed = 0.8f;

    public override void Initialize()
    {
        UpdatesAfter.Add(typeof(SharedMoverController));
        UpdatesAfter.Add(typeof(TileFrictionController));
        base.Initialize();
    }

    public override void UpdateBeforeSolve(bool prediction, float frameTime)
    {
        base.UpdateBeforeSolve(prediction, frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<BMHelicopterComponent, PhysicsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var heli, out var body, out var xform))
        {
            if (prediction && !body.Predict)
                continue;

            if (body.BodyType == BodyType.Static)
                continue;

            Fly(uid, heli, body, xform, SharedBMHelicopterSystem.GetLift(heli, now), frameTime);
        }
    }

    private void Fly(EntityUid uid, BMHelicopterComponent heli, PhysicsComponent body, TransformComponent xform, float altitude, float frameTime)
    {
        var velocity = body.LinearVelocity;
        if (altitude <= 0.01f)
        {
            if (velocity != Vector2.Zero)
                PhysicsSystem.SetLinearVelocity(uid, Vector2.Zero, body: body);
            return;
        }

        var buttons = MoveButtons.None;
        InputMoverComponent? mover = null;
        if (heli.Pilot is { } pilot
            && _mobState.IsAlive(pilot)
            && TryComp(uid, out mover)
            && mover.CanMove)
        {
            buttons = mover.HeldMoveButtons;
        }

        var slow = (buttons & MoveButtons.Walk) != 0;
        var move = SharedMoverController.GetNormalizedMovement(buttons) & MoveButtons.AnyDirection;

        var target = Vector2.Zero;
        if (move != MoveButtons.None && mover != null)
        {
            var local = ButtonsToVector(move);
            if (local.LengthSquared() > 0f)
            {
                var dir = Vector2.Normalize(_mover.GetParentGridAngle(mover).RotateVec(local));
                target = dir * (slow ? heli.SlowSpeed : heli.MaxSpeed) * altitude;
            }
        }

        var rate = target == Vector2.Zero ? heli.Drag : heli.Acceleration;
        var newVelocity = MoveTowards(velocity, target, rate * frameTime);
        if (target == Vector2.Zero && newVelocity.LengthSquared() < StopEpsilonSq)
            newVelocity = Vector2.Zero;

        PhysicsSystem.SetLinearVelocity(uid, newVelocity, body: body);
        PhysicsSystem.SetAngularVelocity(uid, 0f, body: body);

        if (slow || target == Vector2.Zero || newVelocity.Length() < TurnMinSpeed)
            return;

        var heading = _transform.GetWorldRotation(xform);
        var diff = AngleDiff(heading.Theta, target.ToWorldAngle().Theta);
        var maxTurn = heli.TurnRate * frameTime;
        var turn = Math.Clamp(diff, -maxTurn, maxTurn);
        if (Math.Abs(turn) > 0.0001)
            _transform.SetLocalRotation(uid, new Angle(xform.LocalRotation.Theta + turn), xform);
    }

    private static Vector2 MoveTowards(Vector2 current, Vector2 target, float maxDelta)
    {
        var delta = target - current;
        var length = delta.Length();
        if (length <= maxDelta || length < 0.0001f)
            return target;

        return current + delta / length * maxDelta;
    }

    private static double AngleDiff(double from, double to)
    {
        var d = (to - from) % (Math.PI * 2.0);
        if (d > Math.PI)
            d -= Math.PI * 2.0;
        else if (d < -Math.PI)
            d += Math.PI * 2.0;
        return d;
    }

    private static Vector2 ButtonsToVector(MoveButtons buttons)
    {
        var vec = Vector2.Zero;
        if ((buttons & MoveButtons.Up) != 0)
            vec.Y += 1f;
        if ((buttons & MoveButtons.Down) != 0)
            vec.Y -= 1f;
        if ((buttons & MoveButtons.Left) != 0)
            vec.X -= 1f;
        if ((buttons & MoveButtons.Right) != 0)
            vec.X += 1f;
        return vec;
    }
}
