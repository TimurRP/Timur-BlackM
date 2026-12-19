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
using Content.Shared.Stunnable;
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
    [Dependency] private SharedStunSystem _stun = default!;

    private static readonly TimeSpan StartSoundCooldown = TimeSpan.FromSeconds(1.15);
    private static readonly TimeSpan CostInterval = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan ExhaustionStun = TimeSpan.FromSeconds(2.5);
    private static readonly TimeSpan ExhaustionStandWindow = TimeSpan.FromSeconds(0.4);
    private static readonly TimeSpan ExhaustionStandDelay = TimeSpan.FromSeconds(0.12);

    public override void Initialize()
    {
        UpdatesBefore.Add(typeof(SharedMoverController));
        base.Initialize();

        SubscribeLocalEvent<PacedSprintComponent, MoveInputEvent>(OnInput);
        SubscribeLocalEvent<PacedSprintComponent, GetStandUpTimeEvent>(OnGetStandUpTime);
        SubscribeLocalEvent<PacedSprintComponent, KnockedDownEvent>(OnKnockedDown);
        SubscribeLocalEvent<PacedSprintComponent, StunnedEvent>(OnStunned);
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

    private void OnGetStandUpTime(Entity<PacedSprintComponent> ent, ref GetStandUpTimeEvent args)
    {
        if (ent.Comp.ExhaustionStandUntil > _timing.CurTime && args.DoAfterTime > ExhaustionStandDelay)
            args.DoAfterTime = ExhaustionStandDelay;
    }

    private void OnKnockedDown(Entity<PacedSprintComponent> ent, ref KnockedDownEvent args)
    {
        ClearExhaustionStand(ent);
    }

    private void OnStunned(Entity<PacedSprintComponent> ent, ref StunnedEvent args)
    {
        ClearExhaustionStand(ent);
    }

    private void ClearExhaustionStand(Entity<PacedSprintComponent> ent)
    {
        if (_timing.ApplyingState || ent.Comp.ExhaustionStandUntil == TimeSpan.Zero)
            return;

        ent.Comp.ExhaustionStandUntil = TimeSpan.Zero;
        Dirty(ent);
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
        var sprintHeld = (buttons & MoveButtons.Walk) != 0;
        if (!sprintHeld && sprint.SprintReleaseRequired)
        {
            sprint.SprintReleaseRequired = false;
            Dirty(ent);
        }

        if (!sprintHeld || (buttons & MoveButtons.AnyDirection) == 0 ||
            !mover.CanMove || !TryComp<StaminaComponent>(uid, out var stamina) ||
            !TryComp<PhysicsComponent>(uid, out var body) || !CanRun(uid, body))
        {
            SetGait(ent, mover, false);
            return;
        }

        var cost = sprint.StaminaPerSecond * (float) CostInterval.TotalSeconds;
        var remaining = stamina.CritThreshold - stamina.StaminaDamage;
        if (sprint.Winded && !sprint.SprintReleaseRequired && !stamina.Critical && remaining >= cost)
        {
            sprint.Winded = false;
            Dirty(ent);
        }

        var canSprint = !sprint.Winded && !stamina.Critical && remaining > 0f;
        SetGait(ent, mover, canSprint);
        if (!canSprint || !charge || _timing.CurTime < sprint.NextCost || !HasSprintVelocity(body))
            return;

        var exhausted = _stamina.SpendSprintStamina((uid, stamina), cost);
        var overdue = _timing.CurTime - sprint.NextCost;
        sprint.NextCost = (overdue <= _timing.TickPeriod ? sprint.NextCost : _timing.CurTime) + CostInterval;
        if (exhausted)
        {
            sprint.Winded = true;
            sprint.SprintReleaseRequired = true;
            SetGait(ent, mover, false);
            if (_stun.TryUpdateParalyzeDuration(uid, ExhaustionStun, visualized: true))
                sprint.ExhaustionStandUntil = _timing.CurTime + ExhaustionStun + ExhaustionStandWindow;
        }

        Dirty(ent);
    }

    internal static bool HasSprintVelocity(PhysicsComponent body)
    {
        return body.LinearVelocity.LengthSquared() >= 0.01f;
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
