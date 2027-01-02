using System.Numerics;
using Content.Server._BlackM.Environment;
using Content.Shared._BlackM.Vehicles;
using Content.Shared._BlackM.Vehicles.Helicopter;
using Content.Shared.Actions;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Camera;
using Content.Shared.Damage.Systems;
using Content.Shared.Destructible;
using Content.Shared.Explosion;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._BlackM.Vehicles.Helicopter;

public sealed partial class BMHelicopterSystem : SharedBMHelicopterSystem
{
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SharedCameraRecoilSystem _recoil = default!;
    [Dependency] private SharedContentEyeSystem _contentEye = default!;
    [Dependency] private SharedEyeSystem _eye = default!;
    [Dependency] private ViewSubscriberSystem _viewSubscriber = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private ITileDefinitionManager _tileDefs = default!;
    [Dependency] private TileSystem _tiles = default!;
    [Dependency] private NoSpaceSystem _noSpace = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private IRobustRandom _random = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BMHelicopterComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<BMHelicopterComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<BMHelicopterComponent, DestructionEventArgs>(OnDestruction);
        SubscribeLocalEvent<BMHelicopterComponent, EntityTerminatingEvent>(OnTerminating);

        SubscribeLocalEvent<BMHelicopterComponent, BMCarEngineActionEvent>(OnEngineAction);
        SubscribeLocalEvent<BMHelicopterComponent, BMHelicopterLiftActionEvent>(OnLiftAction);
        SubscribeLocalEvent<BMHelicopterComponent, BMCarLightsActionEvent>(OnSpotlightAction);
        SubscribeLocalEvent<BMHelicopterComponent, BMCarExitActionEvent>(OnExitAction);
        SubscribeLocalEvent<BMHelicopterComponent, BMHelicopterAltitudeActionEvent>(OnAltitudeAction);
        SubscribeLocalEvent<BMHelicopterComponent, BMHelicopterRocketsActionEvent>(OnRocketsAction);
        SubscribeLocalEvent<BMHelicopterComponent, GetExplosionResistanceEvent>(OnExplosionResistance);
        SubscribeLocalEvent<BMHelicopterComponent, GetVisMaskEvent>(OnHeliGetVisMask);
        SubscribeLocalEvent<BMHelicopterSpotterComponent, GetVisMaskEvent>(OnSpotterGetVisMask);
        SubscribeNetworkEvent<BMHelicopterFireRocketEvent>(OnFireRocket);
        SubscribeLocalEvent<BMParachutingComponent, ComponentShutdown>(OnParachuteShutdown);

        SubscribeLocalEvent<BMHelicopterCockpitComponent, StrappedEvent>(OnStrapped);
        SubscribeLocalEvent<BMHelicopterCockpitComponent, UnstrappedEvent>(OnUnstrapped);

        InitializeGuns();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = Timing.CurTime;
        var query = EntityQueryEnumerator<BMHelicopterComponent>();
        while (query.MoveNext(out var uid, out var heli))
        {
            Entity<BMHelicopterComponent> ent = (uid, heli);
            var elapsed = now - heli.StateStart;
            switch (heli.State)
            {
                case BMHelicopterState.Starting when elapsed >= heli.StartupTime:
                    SetState(ent, BMHelicopterState.Idle);
                    if (heli.Pilot is { } pilot)
                        _popup.PopupEntity(Loc.GetString("bm-heli-ready"), pilot, pilot);
                    break;
                case BMHelicopterState.Stopping when elapsed >= heli.ShutdownTime:
                    SetState(ent, BMHelicopterState.Off);
                    break;
                case BMHelicopterState.TakingOff when elapsed >= heli.TakeoffTime:
                    SetState(ent, BMHelicopterState.Flying);
                    break;
                case BMHelicopterState.Landing when elapsed >= heli.LandingTime:
                    Touchdown(ent);
                    break;
                case BMHelicopterState.Flying:
                    UpdateClimb(ent, now);
                    break;
            }

            ValidatePilot(ent);

            if (heli.State == BMHelicopterState.Flying && heli.PilotDied && !HasLivePilot(heli) && !heli.PendingEmergency)
            {
                heli.PendingEmergency = true;
                foreach (var who in GetCabin(heli))
                {
                    _popup.PopupEntity(Loc.GetString("bm-heli-emergency"), who, who, PopupType.LargeCaution);
                }

                _audio.PlayPvs(heli.EmergencySound, uid);

                if (GetFlightLevel(heli, now) > LowLevel + 0.01f || IsGoingHigh(heli))
                    StartClimb(ent, LowLevel);
                else
                    StartLanding(ent);
            }

            SyncBodyType(ent);
            SyncInterior(ent);
            UpdateCabinPhysics(ent, now, frameTime);
            UpdateSubscriptions(ent, now);
            UpdateAutoRearm(ent, now);
        }

        UpdatePeekers();
        UpdateParachuters(now);
        UpdateRockets(now);
        UpdateBullets(now);
        UpdateHatches(now);
        UpdateDoorways();
    }

    #region State

    private void SetState(Entity<BMHelicopterComponent> ent, BMHelicopterState state, TimeSpan? start = null)
    {
        var old = ent.Comp.State;
        ent.Comp.State = state;
        ent.Comp.StateStart = start ?? Timing.CurTime;

        if (state != BMHelicopterState.Flying)
        {
            ResetClimb(ent.Comp);
            ent.Comp.PendingLanding = false;
            SetHidden(ent, false);
        }

        if (!IsAirborne(state))
        {
            ent.Comp.PendingEmergency = false;
            ent.Comp.PilotDied = false;
        }

        Dirty(ent);
        SyncBodyType(ent);
        SyncInterior(ent);

        if (IsAirborne(old) != IsAirborne(state))
            RefreshAirViews(ent);
    }

    private bool HasLivePilot(BMHelicopterComponent heli)
    {
        return heli.Pilot is { } pilot && !TerminatingOrDeleted(pilot) && _mobState.IsAlive(pilot);
    }

    private float GetSpeed(EntityUid uid)
    {
        return TryComp<PhysicsComponent>(uid, out var body) ? body.LinearVelocity.Length() : 0f;
    }

    private List<EntityUid> GetCabin(BMHelicopterComponent heli)
    {
        var list = new List<EntityUid>();
        if (heli.InteriorMap is not { } map || TerminatingOrDeleted(map))
            return list;

        var center = new MapCoordinates(Vector2.Zero, Transform(map).MapID);
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(center, 8f))
        {
            list.Add(mob.Owner);
        }

        return list;
    }

    private void UpdateCabinPhysics(Entity<BMHelicopterComponent> ent, TimeSpan now, float frameTime)
    {
        var heli = ent.Comp;
        if (heli.InteriorMap == null || frameTime <= 0f)
            return;

        var velocity = TryComp<PhysicsComponent>(ent, out var body) ? body.LinearVelocity : Vector2.Zero;
        var heading = (float) _transform.GetWorldRotation(ent).Theta;
        if (!float.IsFinite(velocity.X) || !float.IsFinite(velocity.Y) || !float.IsFinite(heading))
            return;

        if (!heli.HasLastVelocity)
        {
            heli.LastVelocity = velocity;
            heli.LastHeading = heading;
            heli.SmoothedAccel = Vector2.Zero;
            heli.HasLastVelocity = true;
            return;
        }

        var accel = (velocity - heli.LastVelocity) / frameTime;
        if (accel.LengthSquared() > 400f)
            accel = Vector2.Zero;

        var dHeading = heading - heli.LastHeading;
        dHeading -= MathF.Tau * MathF.Floor((dHeading + MathF.PI) / MathF.Tau);
        var yaw = dHeading / frameTime;
        if (!float.IsFinite(yaw) || MathF.Abs(yaw) > 20f)
            yaw = 0f;

        var k = 1f - MathF.Exp(-frameTime * 5f);
        heli.SmoothedAccel += (accel - heli.SmoothedAccel) * k;
        heli.YawRate += (yaw - heli.YawRate) * k;
        heli.LastVelocity = velocity;
        heli.LastHeading = heading;

        var flying = IsAirborne(heli.State);
        if (!flying)
            heli.SmoothedAccel = Vector2.Zero;

        var toCabin = -new Angle(heading + MathF.PI);
        var felt = toCabin.RotateVec(-heli.SmoothedAccel);
        var feltLength = felt.Length();

        if (now >= heli.NextShake)
        {
            heli.NextShake = now + TimeSpan.FromSeconds(0.25);
            var cabin = GetCabin(heli);
            if (cabin.Count > 0)
            {
                var rotor = GetRotor(heli, now);
                var vibration = heli.State switch
                {
                    BMHelicopterState.TakingOff or BMHelicopterState.Landing => 0.12f,
                    BMHelicopterState.Flying => 0.035f + 0.004f * velocity.Length(),
                    _ => 0.03f * rotor,
                };

                var gust = Vector2.Zero;
                var strongGust = false;
                if (heli.State == BMHelicopterState.Flying)
                {
                    if (heli.NextTurbulence == TimeSpan.Zero)
                        heli.NextTurbulence = now + TimeSpan.FromSeconds(_random.NextFloat(0.5f, 1.5f) * heli.TurbulenceInterval);

                    if (now >= heli.NextTurbulence)
                    {
                        heli.NextTurbulence = now + TimeSpan.FromSeconds(_random.NextFloat(0.5f, 1.5f) * heli.TurbulenceInterval);
                        strongGust = _random.Prob(heli.TurbulenceStrongChance);
                        var gustAngle = _random.NextFloat() * MathF.Tau;
                        gust = new Vector2(MathF.Cos(gustAngle), MathF.Sin(gustAngle)) * (strongGust ? 0.45f : _random.NextFloat(0.12f, 0.25f));
                    }
                }
                else
                {
                    heli.NextTurbulence = TimeSpan.Zero;
                }

                var side = new Vector2(-heli.YawRate * 0.06f, 0f);
                foreach (var who in cabin)
                {
                    var angle = _random.NextFloat() * MathF.Tau;
                    var kick = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * vibration
                               + felt * 0.035f + side + gust;
                    if (kick.Length() > 0.6f)
                        kick = kick.Normalized() * 0.6f;

                    if (kick.LengthSquared() > 0.0001f)
                        _recoil.KickCamera(who, kick);
                }

                if (strongGust)
                    Lurch(ent, cabin, gust.Normalized() * (heli.LurchThreshold + 0.4f), now, false);
            }
        }

        if (flying && feltLength >= heli.LurchThreshold && now >= heli.NextLurch)
            Lurch(ent, GetCabin(heli), felt, now, true);
    }

    private void Lurch(Entity<BMHelicopterComponent> ent, List<EntityUid> cabin, Vector2 felt, TimeSpan now, bool maneuver)
    {
        var heli = ent.Comp;
        heli.NextLurch = now + heli.LurchCooldown;

        var strength = felt.Length();
        if (strength < 0.01f || cabin.Count == 0)
            return;

        var dir = felt / strength;
        var kick = Math.Clamp(0.3f + 0.1f * (strength - heli.LurchThreshold), 0.3f, 0.6f);
        foreach (var who in cabin)
        {
            _recoil.KickCamera(who, dir * kick);
        }
    }

    #endregion

    #region Controls

    private void OnStrapped(Entity<BMHelicopterCockpitComponent> ent, ref StrappedEvent args)
    {
        if (ent.Comp.Helicopter is not { } uid || !TryComp<BMHelicopterComponent>(uid, out var heli))
            return;

        var who = args.Buckle.Owner;
        if (heli.Pilot == null && _mobState.IsAlive(who))
        {
            TakeControls((uid, heli), who);
            return;
        }

        if (heli.Pilot != who)
            MakeCopilotGunner((uid, heli), who, ent.Owner);
    }

    private void OnUnstrapped(Entity<BMHelicopterCockpitComponent> ent, ref UnstrappedEvent args)
    {
        if (ent.Comp.Helicopter is not { } uid || !TryComp<BMHelicopterComponent>(uid, out var heli))
            return;

        if (heli.Pilot != args.Buckle.Owner)
        {
            ReleaseGunner(args.Buckle.Owner);
            return;
        }

        if (TerminatingOrDeleted(args.Buckle.Owner) || !_mobState.IsAlive(args.Buckle.Owner))
            heli.PilotDied = true;

        ReleaseControls((uid, heli));
        TryHandOver((uid, heli));
    }

    private void ValidatePilot(Entity<BMHelicopterComponent> ent)
    {
        if (ent.Comp.Pilot is not { } pilot)
            return;

        if (!TerminatingOrDeleted(pilot)
            && _mobState.IsAlive(pilot)
            && TryComp<BuckleComponent>(pilot, out var buckle)
            && buckle.BuckledTo is { } seat
            && HasComp<BMHelicopterCockpitComponent>(seat))
        {
            return;
        }

        if (TerminatingOrDeleted(pilot) || !_mobState.IsAlive(pilot))
            ent.Comp.PilotDied = true;

        ReleaseControls(ent);
        TryHandOver(ent);
    }

    private void TryHandOver(Entity<BMHelicopterComponent> ent)
    {
        if (ent.Comp.Interior is not { } grid || !TryComp<BMHelicopterInteriorComponent>(grid, out var interior))
            return;

        foreach (var seat in interior.Cockpits)
        {
            if (!TryComp<StrapComponent>(seat, out var strap))
                continue;

            foreach (var who in strap.BuckledEntities)
            {
                if (!_mobState.IsAlive(who))
                    continue;

                TakeControls(ent, who);
                return;
            }
        }
    }

    private void TakeControls(Entity<BMHelicopterComponent> ent, EntityUid who)
    {
        ent.Comp.Pilot = who;
        ent.Comp.PilotDied = false;
        Dirty(ent);

        RemComp<BMHelicopterPeekerComponent>(who);
        RemComp<BMHelicopterGunnerComponent>(who);
        _mover.SetRelay(who, ent);
        AddViewer(ent, who);

        RemovePilotActions(ent, who);
        AddAction(ent, who, ent.Comp.EngineAction);
        AddAction(ent, who, ent.Comp.LiftAction);
        AddAction(ent, who, ent.Comp.AltitudeAction, IsGoingHigh(ent.Comp));
        AddAction(ent, who, ent.Comp.RocketsAction, ent.Comp.RocketsArmed);
        AddAction(ent, who, ent.Comp.SpotlightAction, ent.Comp.Spotlight);
        AddAction(ent, who, ent.Comp.ExitAction);

        _popup.PopupEntity(Loc.GetString("bm-heli-entered-pilot"), who, who);
    }

    private void ReleaseControls(Entity<BMHelicopterComponent> ent)
    {
        if (ent.Comp.Pilot is not { } who)
            return;

        ent.Comp.Pilot = null;
        Dirty(ent);

        if (TerminatingOrDeleted(who))
            return;

        if (TryComp<RelayInputMoverComponent>(who, out var relay) && relay.RelayEntity == ent.Owner)
            RemComp<RelayInputMoverComponent>(who);

        RemovePilotActions(ent, who);
        RemoveViewer(ent, who);

        if (ent.Comp.RocketsArmed)
        {
            ent.Comp.RocketsArmed = false;
            Dirty(ent);
        }
    }

    private void AddViewer(Entity<BMHelicopterComponent> ent, EntityUid who)
    {
        ent.Comp.Viewers.Add(who);
        _eye.SetTarget(who, ent.Owner);
        SetAirView(who, ent.Comp);
        RefreshSubscriptions(ent);
    }

    private void RemoveViewer(Entity<BMHelicopterComponent> ent, EntityUid who)
    {
        if (!ent.Comp.Viewers.Remove(who))
            return;

        if (!TerminatingOrDeleted(who))
        {
            if (TryComp<EyeComponent>(who, out var eye) && eye.Target == ent.Owner)
                _eye.SetTarget(who, null, eye);

            ResetAirView(who);

            if (TryComp<ActorComponent>(who, out var actor))
                ent.Comp.Subscribed.Remove(actor.PlayerSession);
        }

        RefreshSubscriptions(ent);
    }

    private void SetAirView(EntityUid who, BMHelicopterComponent heli)
    {
        if (TerminatingOrDeleted(who))
            return;

        if (!IsAirborne(heli))
        {
            _contentEye.SetZoom(who, new Vector2(heli.GroundZoom), true);
            _eye.SetPvsScale(who, 1.3f);
            return;
        }

        var high = IsGoingHigh(heli);
        _contentEye.SetZoom(who, new Vector2(high ? heli.HighZoom : heli.AirborneZoom), true);
        _eye.SetPvsScale(who, high ? heli.HighPvsScale : heli.AirbornePvsScale);
    }

    private void ResetAirView(EntityUid who)
    {
        _contentEye.ResetZoom(who);
        _eye.SetPvsScale(who, 1f);
    }

    private void RefreshAirViews(Entity<BMHelicopterComponent> ent)
    {
        foreach (var who in ent.Comp.Viewers)
        {
            SetAirView(who, ent.Comp);
        }

        UpdateHeliEye(ent);
    }

    private void AddAction(Entity<BMHelicopterComponent> ent, EntityUid who, EntProtoId? proto, bool toggled = false)
    {
        if (proto == null)
            return;

        string protoId = proto.Value;
        var action = _actions.AddAction(who, protoId, ent.Owner);
        if (action == null)
            return;

        ent.Comp.PilotActions.Add(action.Value);
        if (toggled)
            _actions.SetToggled(action, true);
    }

    private void RemovePilotActions(Entity<BMHelicopterComponent> ent, EntityUid who)
    {
        _actions.RemoveProvidedActions(who, ent.Owner);
        foreach (var action in ent.Comp.PilotActions)
        {
            QueueDel(action);
        }

        ent.Comp.PilotActions.Clear();
    }

    #endregion

    #region Flight

    private void StopEngine(Entity<BMHelicopterComponent> ent)
    {
        var spool = GetRotor(ent.Comp, Timing.CurTime);
        SetState(ent, BMHelicopterState.Stopping, Timing.CurTime - ent.Comp.ShutdownTime * (1f - spool));
        _audio.PlayPvs(ent.Comp.StopSound, ent);
    }

    private void StartTakeoff(Entity<BMHelicopterComponent> ent)
    {
        ResetClimb(ent.Comp);
        SetState(ent, BMHelicopterState.TakingOff);

        foreach (var who in GetCabin(ent.Comp))
        {
            _popup.PopupEntity(Loc.GetString("bm-heli-cabin-takeoff"), who, who, PopupType.Medium);
        }
    }

    private void StartLanding(Entity<BMHelicopterComponent> ent)
    {
        SetState(ent, BMHelicopterState.Landing);
    }

    private void Touchdown(Entity<BMHelicopterComponent> ent)
    {
        var crashed = !CanLandHere(ent);
        _physics.SetLinearVelocity(ent, Vector2.Zero);

        if (HasLivePilot(ent.Comp))
            SetState(ent, BMHelicopterState.Idle);
        else
            StopEngine(ent);

        var cabin = GetCabin(ent.Comp);
        foreach (var who in cabin)
        {
            _recoil.KickCamera(who, new Vector2(0f, crashed ? -1.2f : -0.35f));
        }

        Downwash(ent);

        if (!crashed)
        {
            _audio.PlayPvs(ent.Comp.TouchdownSound, ent);
            foreach (var who in cabin)
            {
                _popup.PopupEntity(Loc.GetString("bm-heli-cabin-landed"), who, who);
            }

            return;
        }

        _audio.PlayPvs(ent.Comp.CrashSound, ent);
        _damageable.TryChangeDamage(ent.Owner, ent.Comp.CrashDamage);
        foreach (var who in cabin)
        {
            var strapped = TryComp<BuckleComponent>(who, out var buckle) && buckle.Buckled;
            _damageable.TryChangeDamage(who, strapped ? ent.Comp.OccupantCrashDamage * 0.4f : ent.Comp.OccupantCrashDamage, origin: ent.Owner);
            if (!strapped)
                _stun.TryKnockdown(who, TimeSpan.FromSeconds(3), true);

            _popup.PopupEntity(Loc.GetString("bm-heli-crash"), who, who, PopupType.LargeCaution);
        }
    }

    private void Downwash(Entity<BMHelicopterComponent> ent)
    {
        var center = _transform.GetMapCoordinates(ent);
        foreach (var victim in _lookup.GetEntitiesInRange<MobStateComponent>(center, ent.Comp.DownwashRadius))
        {
            if (TryComp<BMParachutingComponent>(victim.Owner, out var chute) && !chute.Landed)
                continue;

            if (victim.Owner == ent.Owner)
                continue;

            var delta = _transform.GetWorldPosition(victim.Owner) - center.Position;
            var dir = delta.LengthSquared() > 0.0001f ? Vector2.Normalize(delta) : new Vector2(1f, 0f);
            _stun.TryKnockdown(victim.Owner, ent.Comp.DownwashKnockdown, true);
            _throwing.TryThrow(victim.Owner, dir * ent.Comp.DownwashThrow, baseThrowSpeed: 6f, pushbackRatio: 0f, recoil: false, playSound: false);
        }
    }

    private bool IsFree(EntityCoordinates coords)
    {
        if (!_turf.TryGetTileRef(coords, out var tile) || tile.Value.Tile.IsEmpty)
            return false;

        return !_turf.IsTileBlocked(tile.Value, CollisionGroup.Impassable);
    }

    private bool CanLandHere(Entity<BMHelicopterComponent> heli)
    {
        foreach (var point in heli.Comp.Footprint)
        {
            if (!IsFree(new EntityCoordinates(heli, point)))
                return false;
        }

        return true;
    }

    private const int GroundLayer = (int) (CollisionGroup.MidImpassable | CollisionGroup.HighImpassable | CollisionGroup.BulletImpassable);
    private const int GroundMask = (int) (CollisionGroup.Impassable | CollisionGroup.MidImpassable | CollisionGroup.HighImpassable);

    private void RepairGroundCollision(EntityUid uid)
    {
        if (!TryComp<FixturesComponent>(uid, out var fixtures))
            return;

        foreach (var (id, fixture) in fixtures.Fixtures)
        {
            if (!fixture.Hard || fixture.CollisionLayer != 0 || fixture.CollisionMask != 0)
                continue;

            _physics.SetCollisionLayer(uid, id, fixture, GroundLayer, fixtures);
            _physics.SetCollisionMask(uid, id, fixture, GroundMask, fixtures);
        }
    }

    private void SyncBodyType(Entity<BMHelicopterComponent> ent)
    {
        if (!TryComp<PhysicsComponent>(ent, out var body))
            return;

        var wanted = IsAirborne(ent.Comp) ? BodyType.KinematicController : BodyType.Kinematic;
        if (body.BodyType == wanted)
            return;

        if (wanted == BodyType.Kinematic)
        {
            _physics.SetLinearVelocity(ent, Vector2.Zero, body: body);
            _physics.SetAngularVelocity(ent, 0f, body: body);
        }

        _physics.SetBodyType(ent, wanted, body: body);
        _physics.WakeBody(ent, body: body);
    }

    private void OnEngineAction(Entity<BMHelicopterComponent> ent, ref BMCarEngineActionEvent args)
    {
        if (args.Handled || ent.Comp.Pilot != args.Performer)
            return;

        args.Handled = true;
        var user = args.Performer;

        switch (ent.Comp.State)
        {
            case BMHelicopterState.Off:
                SetState(ent, BMHelicopterState.Starting);
                _audio.PlayPvs(ent.Comp.StartSound, ent);
                _popup.PopupEntity(Loc.GetString("bm-heli-starting"), user, user);
                break;
            case BMHelicopterState.Stopping:
                var spool = GetRotor(ent.Comp, Timing.CurTime);
                SetState(ent, BMHelicopterState.Starting, Timing.CurTime - ent.Comp.StartupTime * spool);
                _audio.PlayPvs(ent.Comp.StartSound, ent);
                _popup.PopupEntity(Loc.GetString("bm-heli-starting"), user, user);
                break;
            case BMHelicopterState.Starting:
            case BMHelicopterState.Idle:
                StopEngine(ent);
                _popup.PopupEntity(Loc.GetString("bm-heli-stopping"), user, user);
                break;
            default:
                _popup.PopupEntity(Loc.GetString("bm-heli-land-first"), user, user);
                break;
        }
    }

    private void OnLiftAction(Entity<BMHelicopterComponent> ent, ref BMHelicopterLiftActionEvent args)
    {
        if (args.Handled || ent.Comp.Pilot != args.Performer)
            return;

        args.Handled = true;
        var user = args.Performer;

        switch (ent.Comp.State)
        {
            case BMHelicopterState.Idle:
                StartTakeoff(ent);
                _popup.PopupEntity(Loc.GetString("bm-heli-takeoff"), user, user);
                break;
            case BMHelicopterState.Flying:
                if (IsGoingHigh(ent.Comp) || GetFlightLevel(ent.Comp, Timing.CurTime) > LowLevel + 0.01f)
                {
                    if (ent.Comp.PendingLanding)
                    {
                        ent.Comp.PendingLanding = false;
                        _popup.PopupEntity(Loc.GetString("bm-heli-landing-cancelled"), user, user);
                        break;
                    }

                    ent.Comp.PendingLanding = true;
                    StartClimb(ent, LowLevel);
                    _popup.PopupEntity(Loc.GetString("bm-heli-descend-to-land"), user, user);
                    break;
                }

                if (!CanLandHere(ent))
                {
                    _popup.PopupEntity(Loc.GetString("bm-heli-cant-land"), user, user);
                    break;
                }

                StartLanding(ent);
                _popup.PopupEntity(Loc.GetString("bm-heli-landing"), user, user);
                break;
            case BMHelicopterState.TakingOff:
            case BMHelicopterState.Landing:
                break;
            default:
                _popup.PopupEntity(Loc.GetString("bm-heli-not-ready"), user, user);
                break;
        }
    }

    private void OnSpotlightAction(Entity<BMHelicopterComponent> ent, ref BMCarLightsActionEvent args)
    {
        if (args.Handled || ent.Comp.Pilot != args.Performer)
            return;

        args.Handled = true;
        ent.Comp.Spotlight = !ent.Comp.Spotlight;
        _actions.SetToggled(args.Action.Owner, ent.Comp.Spotlight);
        Dirty(ent);

        if (_light.TryGetLight(ent, out var light))
            _light.SetEnabled(ent, ent.Comp.Spotlight, comp: light);

        _audio.PlayPvs(ent.Comp.SpotlightSound, ent);
    }

    private void OnExitAction(Entity<BMHelicopterComponent> ent, ref BMCarExitActionEvent args)
    {
        if (args.Handled || ent.Comp.Pilot != args.Performer)
            return;

        args.Handled = true;
        _buckle.TryUnbuckle(args.Performer, args.Performer, true);
    }

    #endregion

    #region Lifecycle

    private void OnStartup(Entity<BMHelicopterComponent> ent, ref ComponentStartup args)
    {
        RepairGroundCollision(ent);
        SyncBodyType(ent);
        if (_light.TryGetLight(ent, out var light))
            _light.SetEnabled(ent, ent.Comp.Spotlight, comp: light);
    }

    private void OnMapInit(Entity<BMHelicopterComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.Rockets = Math.Clamp(ent.Comp.Rockets, 0, ent.Comp.MaxRockets);
        ResetClimb(ent.Comp);
        Dirty(ent);

        UpdateHeliEye(ent);
        try
        {
            BuildInterior(ent);
        }
        catch (System.Exception e)
        {
            Log.Error($"Не удалось собрать отсек вертолёта {ToPrettyString(ent)}: {e}");
            DestroyInterior(ent);
        }
    }

    private void OnDestruction(EntityUid uid, BMHelicopterComponent comp, DestructionEventArgs args)
    {
        if (!IsAirborne(comp))
            return;

        foreach (var who in GetCabin(comp))
        {
            _damageable.TryChangeDamage(who, comp.OccupantCrashDamage * 3, origin: uid);
        }
    }

    private void OnTerminating(Entity<BMHelicopterComponent> ent, ref EntityTerminatingEvent args)
    {
        ReleaseControls(ent);
        ClearGunners(ent.Owner);
        foreach (var who in new List<EntityUid>(ent.Comp.Viewers))
        {
            StopPeek(who);
            RemoveViewer(ent, who);
        }

        DestroyInterior(ent);
        ClearSubscriptions(ent);
        ClearRocketsFrom(ent.Owner);

        var chutes = EntityQueryEnumerator<BMParachutingComponent>();
        while (chutes.MoveNext(out var chuteUid, out var chute))
        {
            if (chute.Helicopter != ent.Owner)
                continue;

            chute.Helicopter = null;
            Dirty(chuteUid, chute);
        }
    }

    #endregion
}
