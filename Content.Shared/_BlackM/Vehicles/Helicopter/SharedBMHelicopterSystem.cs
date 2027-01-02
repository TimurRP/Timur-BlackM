using Content.Shared.DoAfter;
using Content.Shared.DragDrop;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Physics.Events;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared._BlackM.Vehicles.Helicopter;

public abstract partial class SharedBMHelicopterSystem : EntitySystem
{
    [Dependency] protected IGameTiming Timing = default!;
    [Dependency] protected INetManager Net = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    private static readonly SpriteSpecifier EnterIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/in.svg.192dpi.png"));

    private static readonly SpriteSpecifier ExitIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/eject.svg.192dpi.png"));

    private static readonly SpriteSpecifier PeekIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/examine.svg.192dpi.png"));

    private static readonly SpriteSpecifier RearmIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/pickup.svg.192dpi.png"));

    public const float LowLevel = 1f;
    public const float HighLevel = 2f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BMHelicopterComponent, GetVerbsEvent<AlternativeVerb>>(OnHeliVerbs);
        SubscribeLocalEvent<BMHelicopterComponent, ActivateInWorldEvent>(OnHeliActivate);
        SubscribeLocalEvent<BMHelicopterComponent, CanDropTargetEvent>(OnCanDrop);
        SubscribeLocalEvent<BMHelicopterComponent, DragDropTargetEvent>(OnDragDrop);
        SubscribeLocalEvent<BMHelicopterComponent, BMHelicopterBoardDoAfterEvent>(OnBoardDoAfter);

        SubscribeLocalEvent<BMHelicopterHatchComponent, GetVerbsEvent<AlternativeVerb>>(OnHatchVerbs);
        SubscribeLocalEvent<BMHelicopterHatchComponent, ActivateInWorldEvent>(OnHatchActivate);
        SubscribeLocalEvent<BMHelicopterHatchComponent, BMHelicopterJumpDoAfterEvent>(OnJumpDoAfter);
        SubscribeLocalEvent<BMHelicopterComponent, BMHelicopterRearmDoAfterEvent>(OnRearmDoAfter);

        SubscribeLocalEvent<BMHelicopterComponent, PreventCollideEvent>(OnHeliPreventCollide);

        InitializeDrops();
        InitializeParachute();
    }

    public static float GetRotor(BMHelicopterState state, TimeSpan start, BMHelicopterComponent? heli, TimeSpan now)
    {
        var elapsed = (float) (now - start).TotalSeconds;
        var startup = heli != null ? (float) heli.StartupTime.TotalSeconds : 8f;
        var shutdown = heli != null ? (float) heli.ShutdownTime.TotalSeconds : 6f;
        return state switch
        {
            BMHelicopterState.Off => 0f,
            BMHelicopterState.Starting => Ease(elapsed / startup),
            BMHelicopterState.Stopping => 1f - Ease(elapsed / shutdown),
            _ => 1f,
        };
    }

    public static float GetRotor(BMHelicopterComponent heli, TimeSpan now)
    {
        return GetRotor(heli.State, heli.StateStart, heli, now);
    }

    public static float GetAltitude(BMHelicopterComponent heli, TimeSpan now)
    {
        var elapsed = (float) (now - heli.StateStart).TotalSeconds;
        return heli.State switch
        {
            BMHelicopterState.TakingOff => Ease(elapsed / Math.Max(0.01f, (float) heli.TakeoffTime.TotalSeconds)),
            BMHelicopterState.Flying => GetFlightLevel(heli, now),
            BMHelicopterState.Landing => 1f - Ease(elapsed / Math.Max(0.01f, (float) heli.LandingTime.TotalSeconds)),
            _ => 0f,
        };
    }

    public static float GetFlightLevel(BMHelicopterComponent heli, TimeSpan now)
    {
        if (heli.ClimbDuration <= 0f)
            return Math.Clamp(heli.ClimbTo, LowLevel, HighLevel);

        var t = (float) (now - heli.ClimbStart).TotalSeconds / heli.ClimbDuration;
        var level = heli.ClimbFrom + (heli.ClimbTo - heli.ClimbFrom) * Ease(t);
        return Math.Clamp(level, LowLevel, HighLevel);
    }

    public static float GetLift(BMHelicopterComponent heli, TimeSpan now)
    {
        return Math.Min(GetAltitude(heli, now), 1f);
    }

    public static float GetHighness(BMHelicopterComponent heli, TimeSpan now)
    {
        return Math.Clamp(GetAltitude(heli, now) - 1f, 0f, 1f);
    }

    public static bool IsClimbing(BMHelicopterComponent heli, TimeSpan now)
    {
        return heli.State == BMHelicopterState.Flying
               && heli.ClimbDuration > 0f
               && now < heli.ClimbStart + TimeSpan.FromSeconds(heli.ClimbDuration);
    }

    public static bool IsRocketAltitudeOk(BMHelicopterComponent heli, TimeSpan now)
    {
        return !IsGoingHigh(heli) && GetFlightLevel(heli, now) <= heli.RocketMaxLevel;
    }

    public static bool IsGoingHigh(BMHelicopterComponent heli)
    {
        return heli.State == BMHelicopterState.Flying && heli.ClimbTo >= HighLevel - 0.01f;
    }

    public static float GetCabinZoom(BMHelicopterComponent heli, TimeSpan now)
    {
        var altitude = GetAltitude(heli, now);
        if (altitude <= 1f)
            return heli.CabinZoomGround + (heli.CabinZoomLow - heli.CabinZoomGround) * altitude;

        return heli.CabinZoomLow + (heli.CabinZoomHigh - heli.CabinZoomLow) * Math.Clamp(altitude - 1f, 0f, 1f);
    }

    public static bool IsAirborne(BMHelicopterState state)
    {
        return state is BMHelicopterState.TakingOff or BMHelicopterState.Flying or BMHelicopterState.Landing;
    }

    public static bool IsAirborne(BMHelicopterComponent heli)
    {
        return IsAirborne(heli.State);
    }

    public static bool IsRunning(BMHelicopterState state)
    {
        return state is BMHelicopterState.Idle or BMHelicopterState.TakingOff or BMHelicopterState.Flying or BMHelicopterState.Landing;
    }

    public static float Ease(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    protected bool TryGetInterior(EntityUid uid, out Entity<BMHelicopterInteriorComponent> interior)
    {
        interior = default;
        if (Transform(uid).GridUid is not { } grid || !TryComp<BMHelicopterInteriorComponent>(grid, out var comp))
            return false;

        interior = (grid, comp);
        return true;
    }

    private void OnHeliVerbs(Entity<BMHelicopterComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || IsAirborne(ent.Comp) || !HasComp<MobStateComponent>(args.User))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("bm-heli-verb-board"),
            Icon = EnterIcon,
            Priority = 3,
            Act = () => TryStartBoard(ent, user, user),
        });

        if (NeedsRearm(ent.Comp))
        {
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("bm-heli-verb-rearm", ("count", ent.Comp.Rockets), ("max", ent.Comp.MaxRockets)),
                Icon = RearmIcon,
                Priority = 2,
                Act = () => TryStartRearm(ent, user),
            });
        }
    }

    public static bool NeedsRearm(BMHelicopterComponent heli)
    {
        return heli.Rockets < heli.MaxRockets || heli.GunAmmo < heli.GunMaxAmmo;
    }

    public bool TryStartRearm(Entity<BMHelicopterComponent> heli, EntityUid user)
    {
        if (IsAirborne(heli.Comp) || !NeedsRearm(heli.Comp))
            return false;

        var args = new DoAfterArgs(EntityManager, user, heli.Comp.RearmTime, new BMHelicopterRearmDoAfterEvent(), heli.Owner, target: heli.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            DistanceThreshold = 2.5f,
        };

        return _doAfter.TryStartDoAfter(args);
    }

    private void OnRearmDoAfter(Entity<BMHelicopterComponent> ent, ref BMHelicopterRearmDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (Net.IsServer)
            Rearm(ent, args.User);
    }

    private void OnHeliActivate(Entity<BMHelicopterComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        args.Handled = TryStartBoard(ent, args.User, args.User);
    }

    private void OnCanDrop(Entity<BMHelicopterComponent> ent, ref CanDropTargetEvent args)
    {
        args.Handled = true;
        args.CanDrop |= !IsAirborne(ent.Comp) && HasComp<MobStateComponent>(args.Dragged);
    }

    private void OnDragDrop(Entity<BMHelicopterComponent> ent, ref DragDropTargetEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = TryStartBoard(ent, args.User, args.Dragged);
    }

    public bool TryStartBoard(Entity<BMHelicopterComponent> heli, EntityUid user, EntityUid who)
    {
        if (IsAirborne(heli.Comp) || !HasComp<MobStateComponent>(who))
            return false;

        var delay = user == who ? heli.Comp.EnterDelay : heli.Comp.PutInDelay;
        var args = new DoAfterArgs(EntityManager, user, delay, new BMHelicopterBoardDoAfterEvent(), heli.Owner, target: who)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
        };

        return _doAfter.TryStartDoAfter(args);
    }

    private void OnBoardDoAfter(Entity<BMHelicopterComponent> ent, ref BMHelicopterBoardDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (Net.IsServer)
            Board(ent, args.Target ?? args.User, args.User);
    }

    private void OnHatchVerbs(Entity<BMHelicopterHatchComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !TryGetInterior(ent, out var interior))
            return;

        var user = args.User;
        var state = interior.Comp.State;

        if (!IsAirborne(state))
        {
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("bm-heli-verb-exit"),
                Icon = ExitIcon,
                Priority = 3,
                Act = () => UseHatch(ent, user),
            });
        }
        else if (state == BMHelicopterState.Flying)
        {
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("bm-heli-verb-jump"),
                Icon = ExitIcon,
                Priority = 3,
                Act = () => UseHatch(ent, user),
            });
        }

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("bm-heli-verb-peek"),
            Icon = PeekIcon,
            Priority = 1,
            Act = () =>
            {
                if (Net.IsServer)
                    Peek(ent, user);
            },
        });
    }

    private void OnHatchActivate(Entity<BMHelicopterHatchComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        args.Handled = true;
        UseHatch(ent, args.User);
    }

    private void UseHatch(Entity<BMHelicopterHatchComponent> ent, EntityUid user)
    {
        if (!TryGetInterior(ent, out var interior))
            return;

        var state = interior.Comp.State;
        if (!IsAirborne(state))
        {
            if (Net.IsServer)
                Disembark(ent, user);
            return;
        }

        if (state != BMHelicopterState.Flying || !interior.Comp.JumpReady)
        {
            if (Net.IsServer)
                JumpRefused(ent, user, state);
            return;
        }

        var delay = TryComp<BMHelicopterComponent>(interior.Comp.Helicopter, out var heli) ? heli.JumpDelay : TimeSpan.FromSeconds(1.2);
        var args = new DoAfterArgs(EntityManager, user, delay, new BMHelicopterJumpDoAfterEvent(), ent.Owner, target: ent.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
        };

        _doAfter.TryStartDoAfter(args);
    }

    private void OnJumpDoAfter(Entity<BMHelicopterHatchComponent> ent, ref BMHelicopterJumpDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (Net.IsServer)
            Jump(ent, args.User);
    }

    protected virtual void Board(Entity<BMHelicopterComponent> heli, EntityUid who, EntityUid user)
    {
    }

    protected virtual void Disembark(Entity<BMHelicopterHatchComponent> hatch, EntityUid user)
    {
    }

    protected virtual void Jump(Entity<BMHelicopterHatchComponent> hatch, EntityUid user)
    {
    }

    protected virtual void JumpRefused(Entity<BMHelicopterHatchComponent> hatch, EntityUid user, BMHelicopterState state)
    {
    }

    protected virtual void Rearm(Entity<BMHelicopterComponent> heli, EntityUid user)
    {
    }

    protected virtual void Peek(Entity<BMHelicopterHatchComponent> hatch, EntityUid user)
    {
    }

    private void OnHeliPreventCollide(Entity<BMHelicopterComponent> ent, ref PreventCollideEvent args)
    {
        if (args.Cancelled)
            return;

        if (IsAirborne(ent.Comp))
            args.Cancelled = true;
    }
}
