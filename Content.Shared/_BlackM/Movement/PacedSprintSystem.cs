using Content.Shared.Buckle.Components;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Gravity;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Standing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Controllers;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Shared._BlackM.Movement;

public sealed partial class PacedSprintSystem : VirtualController
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private MobStateSystem _mob = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedStaminaSystem _stamina = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    private static readonly TimeSpan StartSoundCooldown = TimeSpan.FromSeconds(1.15);
    private static readonly TimeSpan CostInterval = TimeSpan.FromSeconds(0.25);

    public override void Initialize()
    {
        UpdatesBefore.Add(typeof(SharedMoverController));
        base.Initialize();

        SubscribeLocalEvent<PacedSprintComponent, MoveInputEvent>(OnInput);
        SubscribeLocalEvent<PacedSprintComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<PacedSprintComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnState(Entity<PacedSprintComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (TryComp<InputMoverComponent>(ent, out var mover))
            mover.SprintOverride = ent.Comp.SprintActive;
    }

    private void OnShutdown(Entity<PacedSprintComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<InputMoverComponent>(ent, out var mover))
            mover.SprintOverride = null;
    }

    private void OnInput(Entity<PacedSprintComponent> ent, ref MoveInputEvent args)
    {
        if (_timing.ApplyingState || (_net.IsClient && _players.LocalEntity != ent.Owner))
            return;

        UpdateGait(ent, args.Entity.Comp, false);
    }

    public override void UpdateBeforeSolve(bool prediction, float frameTime)
    {
        base.UpdateBeforeSolve(prediction, frameTime);
        if (!_timing.InSimulation)
            return;

        var query = EntityQueryEnumerator<PacedSprintComponent, InputMoverComponent>();
        while (query.MoveNext(out var uid, out var sprint, out var mover))
        {
            if (_net.IsClient && _players.LocalEntity != uid)
                continue;

            UpdateGait((uid, sprint), mover, true);
        }
    }

    private void UpdateGait(Entity<PacedSprintComponent> ent, InputMoverComponent mover, bool charge)
    {
        var (uid, sprint) = ent;
        if (_net.IsServer && !HasComp<ActorComponent>(uid))
        {
            SetGait(ent, mover, null);
            return;
        }

        var buttons = SharedMoverController.GetNormalizedMovement(mover.HeldMoveButtons);
        if ((buttons & MoveButtons.Walk) == 0 || (buttons & MoveButtons.AnyDirection) == 0 ||
            !mover.CanMove || !TryComp<StaminaComponent>(uid, out var stamina) ||
            !TryComp<PhysicsComponent>(uid, out var body) || !CanRun(uid, body))
        {
            SetGait(ent, mover, false);
            return;
        }

        var limit = stamina.CritThreshold * sprint.StopAtDamage;
        var winded = stamina.Critical || stamina.StaminaDamage >= limit ||
                     sprint.Winded && stamina.StaminaDamage > stamina.CritThreshold * sprint.ResumeAtDamage;
        if (sprint.Winded != winded)
        {
            sprint.Winded = winded;
            Dirty(ent);
        }

        SetGait(ent, mover, !winded);
        if (winded || !charge || _timing.CurTime < sprint.NextCost || body.LinearVelocity.LengthSquared() < 0.01f)
            return;

        var cost = sprint.StaminaPerSecond * (float) CostInterval.TotalSeconds;
        _stamina.SpendSprintStamina((uid, stamina), MathF.Min(cost, limit - stamina.StaminaDamage));
        var overdue = _timing.CurTime - sprint.NextCost;
        sprint.NextCost = (overdue <= _timing.TickPeriod ? sprint.NextCost : _timing.CurTime) + CostInterval;
        if (stamina.StaminaDamage >= limit)
        {
            sprint.Winded = true;
            SetGait(ent, mover, false);
        }

        Dirty(ent);
    }

    private bool CanRun(EntityUid uid, PhysicsComponent body)
    {
        return body.BodyStatus == BodyStatus.OnGround && _mob.IsAlive(uid) &&
               !HasComp<RelayInputMoverComponent>(uid) && !HasComp<MovementRelayTargetComponent>(uid) &&
               !_standing.IsDown(uid) && !_gravity.IsWeightless(uid) && !_containers.IsEntityInContainer(uid) &&
               !(TryComp<BuckleComponent>(uid, out var buckle) && buckle.Buckled) &&
               !(TryComp<PullableComponent>(uid, out var pull) && pull.BeingPulled) &&
               !(TryComp<CuffableComponent>(uid, out var cuffs) && !cuffs.CanStillInteract);
    }

    private void SetGait(Entity<PacedSprintComponent> ent, InputMoverComponent mover, bool? running)
    {
        mover.SprintOverride = running;
        if (ent.Comp.SprintActive == running)
            return;

        ent.Comp.SprintActive = running;
        if (running == true)
        {
            ent.Comp.Started = _timing.CurTime;
            if (_timing.CurTime >= ent.Comp.NextStartSound)
            {
                ent.Comp.NextStartSound = _timing.CurTime + StartSoundCooldown;
                _audio.PlayPredicted(ent.Comp.StartSound, ent.Owner, ent.Owner);
            }
        }

        Dirty(ent);
    }

    public static float GetSpeed(PacedSprintComponent sprint, TimeSpan now, float walk, float run)
    {
        var elapsed = (float) (now - sprint.Started).TotalSeconds;
        var t = Math.Clamp(elapsed / MathF.Max(0.001f, sprint.RampSeconds), 0f, 1f);
        var top = run * sprint.TopSpeedFactor;
        return top - MathF.Max(0f, top - walk) * (1f - t) * (1f - t);
    }
}
