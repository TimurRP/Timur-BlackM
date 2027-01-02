using System.Numerics;
using Content.Shared.Friction;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Controllers;
using Robust.Shared.Timing;

namespace Content.Shared._BlackM.Vehicles.Helicopter;

public sealed partial class BMParachuteController : VirtualController
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMoverController _mover = default!;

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
        var query = EntityQueryEnumerator<BMParachutingComponent, PhysicsComponent>();
        while (query.MoveNext(out var uid, out var chute, out var body))
        {
            if (prediction && !body.Predict)
                continue;

            if (chute.Landed || body.BodyType == BodyType.Static)
                continue;

            var progress = SharedBMHelicopterSystem.GetParachuteProgress(chute, now);
            if (progress >= 1f)
            {
                if (body.LinearVelocity != Vector2.Zero)
                    PhysicsSystem.SetLinearVelocity(uid, Vector2.Zero, body: body);
                continue;
            }

            var drift = chute.Drift * MathF.Max(0f, 1f - progress * 2f);

            var steer = Vector2.Zero;
            var canopy = SharedBMHelicopterSystem.GetCanopyOpen(chute, now);
            if (canopy > 0.5f && TryComp<InputMoverComponent>(uid, out var mover))
            {
                var buttons = SharedMoverController.GetNormalizedMovement(mover.HeldMoveButtons) & MoveButtons.AnyDirection;
                var local = Vector2.Zero;
                if ((buttons & MoveButtons.Up) != 0)
                    local.Y += 1f;
                if ((buttons & MoveButtons.Down) != 0)
                    local.Y -= 1f;
                if ((buttons & MoveButtons.Left) != 0)
                    local.X -= 1f;
                if ((buttons & MoveButtons.Right) != 0)
                    local.X += 1f;

                if (local.LengthSquared() > 0f)
                    steer = Vector2.Normalize(_mover.GetParentGridAngle(mover).RotateVec(local)) * chute.SteerSpeed;
            }

            var velocity = drift + steer;
            if (float.IsNaN(velocity.X) || float.IsNaN(velocity.Y))
                velocity = Vector2.Zero;

            PhysicsSystem.SetLinearVelocity(uid, velocity, body: body);
            PhysicsSystem.SetAngularVelocity(uid, 0f, body: body);
        }
    }
}
