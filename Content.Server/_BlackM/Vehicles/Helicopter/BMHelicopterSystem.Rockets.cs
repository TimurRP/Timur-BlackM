using System.Numerics;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._BlackM.Vehicles.Helicopter;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.Server._BlackM.Vehicles.Helicopter;

public sealed partial class BMHelicopterSystem
{
    [Dependency] private ExplosionSystem _explosion = default!;

    private static readonly TimeSpan EmptyRetry = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan TooCloseRetry = TimeSpan.FromSeconds(0.4);
    private static readonly TimeSpan TooHighRetry = TimeSpan.FromSeconds(1);

    private void OnRocketsAction(Entity<BMHelicopterComponent> ent, ref BMHelicopterRocketsActionEvent args)
    {
        if (args.Handled || ent.Comp.Pilot != args.Performer)
            return;

        args.Handled = true;
        var user = args.Performer;

        ent.Comp.RocketsArmed = !ent.Comp.RocketsArmed;
        _actions.SetToggled(args.Action.Owner, ent.Comp.RocketsArmed);
        Dirty(ent);

        if (!ent.Comp.RocketsArmed)
        {
            _popup.PopupEntity(Loc.GetString("bm-heli-rockets-safe"), user, user);
            return;
        }

        var msg = ent.Comp.Rockets <= 0 ? "bm-heli-rockets-armed-empty" : "bm-heli-rockets-armed";
        _popup.PopupEntity(Loc.GetString(msg, ("count", ent.Comp.Rockets)), user, user);
    }

    private void OnFireRocket(BMHelicopterFireRocketEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user)
            return;

        if (!TryGetEntity(msg.Helicopter, out var heliUid) || !TryComp<BMHelicopterComponent>(heliUid, out var heli))
            return;

        Entity<BMHelicopterComponent> ent = (heliUid.Value, heli);
        var now = Timing.CurTime;

        if (heli.Pilot != user || !_mobState.IsAlive(user) || !heli.RocketsArmed)
            return;

        if (heli.State != BMHelicopterState.Flying || now < heli.NextRocket)
            return;

        if (!IsRocketAltitudeOk(heli, now))
        {
            heli.NextRocket = now + TooHighRetry;
            Dirty(ent);
            _popup.PopupEntity(Loc.GetString("bm-heli-rockets-too-high"), user, user, PopupType.SmallCaution);
            return;
        }

        if (heli.Rockets <= 0)
        {
            heli.NextRocket = now + EmptyRetry;
            Dirty(ent);
            _audio.PlayEntity(heli.RocketEmptySound, user, user);
            _popup.PopupEntity(Loc.GetString("bm-heli-rockets-empty"), user, user, PopupType.SmallCaution);
            return;
        }

        var targetCoords = GetCoordinates(msg.Target);
        if (!targetCoords.IsValid(EntityManager))
            return;

        var target = _transform.ToMapCoordinates(targetCoords);
        var (origin, rotation) = _transform.GetWorldPositionRotation(ent.Owner);
        var mapId = Transform(ent.Owner).MapID;
        if (target.MapId != mapId || mapId == MapId.Nullspace)
            return;

        var delta = target.Position - origin;
        var distance = delta.Length();
        if (float.IsNaN(distance))
            return;

        if (distance < heli.RocketMinRange)
        {
            heli.NextRocket = now + TooCloseRetry;
            Dirty(ent);
            _popup.PopupEntity(Loc.GetString("bm-heli-rockets-too-close"), user, user, PopupType.SmallCaution);
            return;
        }

        var dir = delta / distance;
        if (distance > heli.RocketMaxRange)
        {
            distance = heli.RocketMaxRange;
            target = new MapCoordinates(origin + dir * distance, mapId);
        }

        var spread = heli.RocketSpread * (distance / heli.RocketMaxRange);
        if (GetFlightLevel(heli, now) > LowLevel + 0.05f)
            spread *= heli.RocketHighSpreadMultiplier;

        var angle = _random.NextFloat() * MathF.Tau;
        var radius = MathF.Sqrt(_random.NextFloat()) * spread;
        var aim = target.Position + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;

        var side = heli.NextPod % 2 == 0 ? 1f : -1f;
        heli.NextPod++;
        var pod = origin + rotation.RotateVec(new Vector2(heli.RocketPodOffset.X * side, heli.RocketPodOffset.Y));

        var flight = aim - pod;
        var flightLength = flight.Length();
        if (flightLength < 0.1f)
            return;

        var flightDir = flight / flightLength;
        var speed = Math.Max(1f, heli.RocketSpeed);

        heli.Rockets--;
        heli.NextRocket = now + heli.RocketCooldown;
        Dirty(ent);

        var rocket = Spawn(heli.RocketPrototype, new MapCoordinates(pod, mapId));
        _transform.SetWorldRotation(rocket, flightDir.ToWorldAngle());

        if (TryComp<PhysicsComponent>(rocket, out var body))
        {
            _physics.SetBodyStatus(rocket, body, BodyStatus.InAir);
            _physics.SetLinearVelocity(rocket, flightDir * speed, body: body);
        }

        var comp = EnsureComp<BMHelicopterRocketComponent>(rocket);
        comp.ExplodeAt = now + TimeSpan.FromSeconds(flightLength / speed);
        comp.Target = new MapCoordinates(aim, mapId);
        comp.Launcher = ent.Owner;
        comp.Shooter = user;
        comp.ExplosionType = heli.RocketExplosionType;
        comp.TotalIntensity = heli.RocketTotalIntensity;
        comp.Slope = heli.RocketIntensitySlope;
        comp.MaxIntensity = heli.RocketMaxIntensity;
        comp.MaxTileBreak = heli.RocketMaxTileBreak;

        _audio.PlayPvs(heli.RocketSound, ent.Owner);
        _audio.PlayEntity(heli.RocketSound, user, user);

        if (heli.Rockets == 0 || heli.Rockets <= 4 || heli.Rockets % 5 == 0)
            _popup.PopupEntity(Loc.GetString("bm-heli-rockets-left", ("count", heli.Rockets)), user, user);
    }

    private void UpdateAutoRearm(Entity<BMHelicopterComponent> ent, TimeSpan now)
    {
        var heli = ent.Comp;
        if (IsAirborne(heli) || !NeedsRearm(heli))
        {
            heli.NextAutoRearm = now + heli.AutoRearmInterval;
            return;
        }

        if (now < heli.NextAutoRearm)
            return;

        heli.NextAutoRearm = now + heli.AutoRearmInterval;
        heli.Rockets = Math.Min(heli.MaxRockets, heli.Rockets + Math.Max(1, heli.AutoRearmStep));
        RearmGuns(heli, Math.Max(1, heli.GunAutoRearmStep));
        Dirty(ent);
        _audio.PlayPvs(heli.RearmSound, ent.Owner);

        if (!NeedsRearm(heli) && heli.Pilot is { } pilot)
            _popup.PopupEntity(Loc.GetString("bm-heli-rearmed", ("count", heli.Rockets)), pilot, pilot);
    }

    private void UpdateRockets(TimeSpan now)
    {
        var explode = new List<(EntityUid Uid, BMHelicopterRocketComponent Comp)>();
        var query = EntityQueryEnumerator<BMHelicopterRocketComponent>();
        while (query.MoveNext(out var uid, out var rocket))
        {
            if (rocket.Exploded || now < rocket.ExplodeAt)
                continue;

            explode.Add((uid, rocket));
        }

        foreach (var (uid, rocket) in explode)
        {
            rocket.Exploded = true;

            var where = _transform.GetMapCoordinates(uid);
            if (where.MapId == MapId.Nullspace)
                where = rocket.Target;

            if (where.MapId != MapId.Nullspace)
            {
                _explosion.QueueExplosion(where,
                    rocket.ExplosionType,
                    rocket.TotalIntensity,
                    rocket.Slope,
                    rocket.MaxIntensity,
                    rocket.Shooter ?? rocket.Launcher,
                    maxTileBreak: rocket.MaxTileBreak);
            }

            QueueDel(uid);
        }
    }

    private void ClearRocketsFrom(EntityUid heli)
    {
        var query = EntityQueryEnumerator<BMHelicopterRocketComponent>();
        while (query.MoveNext(out _, out var rocket))
        {
            if (rocket.Launcher == heli)
                rocket.Launcher = null;
        }
    }

    protected override void Rearm(Entity<BMHelicopterComponent> heli, EntityUid user)
    {
        if (IsAirborne(heli.Comp) || !NeedsRearm(heli.Comp))
            return;

        heli.Comp.Rockets = heli.Comp.MaxRockets;
        heli.Comp.GunAmmo = heli.Comp.GunMaxAmmo;
        Dirty(heli);
        _audio.PlayPvs(heli.Comp.RearmSound, heli);
        _popup.PopupEntity(Loc.GetString("bm-heli-rearmed", ("count", heli.Comp.Rockets)), user, user);
    }
}

[RegisterComponent]
public sealed partial class BMHelicopterRocketComponent : Component
{
    [ViewVariables]
    public TimeSpan ExplodeAt;

    [ViewVariables]
    public MapCoordinates Target;

    [ViewVariables]
    public EntityUid? Launcher;

    [ViewVariables]
    public EntityUid? Shooter;

    [ViewVariables]
    public string ExplosionType = "Default";

    [ViewVariables]
    public float TotalIntensity = 120f;

    [ViewVariables]
    public float Slope = 6f;

    [ViewVariables]
    public float MaxIntensity = 30f;

    [ViewVariables]
    public int MaxTileBreak = 1;

    [ViewVariables]
    public bool Exploded;
}
