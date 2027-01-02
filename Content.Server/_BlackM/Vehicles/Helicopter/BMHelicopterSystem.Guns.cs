using System.Numerics;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._BlackM.Vehicles.Helicopter;
using Content.Shared.Buckle.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;

namespace Content.Server._BlackM.Vehicles.Helicopter;

public sealed partial class BMHelicopterSystem
{
    [Dependency] private GunSystem _gun = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    private const string GroundImpactEffect = "BulletImpactEffect";

    private const string DoorwayFixture = "doorway";

    private readonly List<(EntityUid Hatch, EntityUid Item)> _doorwayQueue = new();
    private static readonly TimeSpan GunWarningCooldown = TimeSpan.FromSeconds(1.5);

    private void InitializeGuns()
    {
        SubscribeNetworkEvent<BMHelicopterFireGunEvent>(OnFireGun);
        SubscribeLocalEvent<BMHelicopterHatchComponent, StartCollideEvent>(OnDoorwayCollide);
    }

    #region Gunners

    private void MakeCopilotGunner(Entity<BMHelicopterComponent> ent, EntityUid who, EntityUid seat)
    {
        if (!_mobState.IsAlive(who) || ent.Comp.Pilot == who)
            return;

        StopPeek(who);

        var gunner = EnsureComp<BMHelicopterGunnerComponent>(who);
        gunner.Helicopter = ent.Owner;
        gunner.Seat = seat;
        gunner.NextShot = TimeSpan.Zero;
        Dirty(who, gunner);

        AddViewer(ent, who);
        _popup.PopupEntity(Loc.GetString("bm-heli-gunner-hint", ("ammo", ent.Comp.GunAmmo)), who, who);
    }

    private void ReleaseGunner(EntityUid who)
    {
        if (!TryComp<BMHelicopterGunnerComponent>(who, out var gunner))
            return;

        var heliUid = gunner.Helicopter;
        RemComp<BMHelicopterGunnerComponent>(who);

        if (heliUid is { } uid && TryComp<BMHelicopterComponent>(uid, out var heli) && heli.Pilot != who)
            RemoveViewer((uid, heli), who);
    }

    private void ClearGunners(EntityUid heli)
    {
        var list = new List<EntityUid>();
        var query = EntityQueryEnumerator<BMHelicopterGunnerComponent>();
        while (query.MoveNext(out var uid, out var gunner))
        {
            if (gunner.Helicopter == heli)
                list.Add(uid);
        }

        foreach (var uid in list)
        {
            RemComp<BMHelicopterGunnerComponent>(uid);
        }
    }

    #endregion

    #region Firing

    private void OnFireGun(BMHelicopterFireGunEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user)
            return;

        if (!TryGetEntity(msg.Helicopter, out var heliUid) || !TryComp<BMHelicopterComponent>(heliUid, out var heli))
            return;

        if (!TryComp<BMHelicopterGunnerComponent>(user, out var gunner) || gunner.Helicopter != heliUid)
            return;

        if (!_mobState.IsAlive(user)
            || !TryComp<BuckleComponent>(user, out var buckle)
            || buckle.BuckledTo != gunner.Seat
            || gunner.Seat == null)
        {
            ReleaseGunner(user);
            return;
        }

        var now = Timing.CurTime;
        var interval = TimeSpan.FromSeconds(1f / Math.Max(1f, heli.GunFireRate));
        if (now < gunner.NextShot - TimeSpan.FromSeconds(0.03))
            return;

        Entity<BMHelicopterComponent> ent = (heliUid.Value, heli);

        if (!IsRocketAltitudeOk(heli, now))
        {
            gunner.NextShot = now + TimeSpan.FromSeconds(0.5);
            GunWarning(user, gunner, now, "bm-heli-gun-too-high");
            return;
        }

        if (heli.GunAmmo <= 0)
        {
            gunner.NextShot = now + TimeSpan.FromSeconds(0.5);
            if (now >= gunner.NextWarning)
                _audio.PlayEntity(heli.GunEmptySound, user, user);
            GunWarning(user, gunner, now, "bm-heli-gun-empty");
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

        var local = (-rotation).RotateVec(target.Position - origin);
        var side = local.X <= 0f ? 1f : -1f;
        if (gunner.Side != (int) side)
        {
            gunner.Side = (int) side;
            Dirty(user, gunner);
        }

        var mount = origin + rotation.RotateVec(new Vector2(-side * heli.GunMountOffset.X, heli.GunMountOffset.Y));

        var delta = target.Position - mount;
        var distance = delta.Length();
        if (float.IsNaN(distance) || distance < 0.05f)
            return;

        var outward = rotation.RotateVec(new Vector2(-side, 0f));
        var aimAngle = MathF.Atan2(delta.Y, delta.X);
        var outAngle = MathF.Atan2(outward.Y, outward.X);
        var diff = aimAngle - outAngle;
        diff -= MathF.Tau * MathF.Floor((diff + MathF.PI) / MathF.Tau);
        var half = MathHelper.DegreesToRadians(heli.GunArc / 2f);
        diff = Math.Clamp(diff, -half, half);

        var spread = MathHelper.DegreesToRadians(heli.GunSpread);
        if (heli.State == BMHelicopterState.Flying)
            spread *= 1f + 0.003f * GetSpeed(ent.Owner);
        var angle = outAngle + diff + _random.NextFloat(-spread, spread);
        var dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));

        var range = Math.Min(distance, heli.GunRange);
        var speed = Math.Max(5f, heli.GunSpeed);

        gunner.NextShot = (gunner.NextShot > now - interval ? gunner.NextShot : now) + interval;
        gunner.Shots++;
        heli.GunAmmo--;
        Dirty(ent);

        var tracer = heli.GunTracerEvery > 0 && gunner.Shots % heli.GunTracerEvery == 0;
        var bullet = Spawn(tracer ? heli.GunTracer : heli.GunBullet, new MapCoordinates(mount, mapId));
        _gun.ShootProjectile(bullet, dir, Vector2.Zero, ent.Owner, user, speed);

        if (IsAirborne(heli))
        {
            var comp = EnsureComp<BMHelicopterBulletComponent>(bullet);
            comp.ArmAt = now + TimeSpan.FromSeconds(Math.Max(0f, range - 0.6f) / speed);
            comp.EndAt = now + TimeSpan.FromSeconds((range + 0.6f) / speed);
            Dirty(bullet, comp);
        }

        _audio.PlayPvs(heli.GunSound, ent.Owner);
        if (gunner.Seat is { } seat)
            _audio.PlayPvs(heli.GunSound, seat);

        _recoil.KickCamera(user, -dir * 0.08f);
    }

    private void GunWarning(EntityUid user, BMHelicopterGunnerComponent gunner, TimeSpan now, string message)
    {
        if (now < gunner.NextWarning)
            return;

        gunner.NextWarning = now + GunWarningCooldown;
        _popup.PopupEntity(Loc.GetString(message), user, user, PopupType.SmallCaution);
    }

    private void UpdateBullets(TimeSpan now)
    {
        var ended = new List<EntityUid>();
        var query = EntityQueryEnumerator<BMHelicopterBulletComponent>();
        while (query.MoveNext(out var uid, out var bullet))
        {
            if (bullet.EndAt != TimeSpan.Zero && now >= bullet.EndAt)
                ended.Add(uid);
        }

        foreach (var uid in ended)
        {
            var where = _transform.GetMapCoordinates(uid);
            if (where.MapId != MapId.Nullspace)
                Spawn(GroundImpactEffect, where);

            QueueDel(uid);
        }
    }

    private void RearmGuns(BMHelicopterComponent heli, int amount)
    {
        heli.GunAmmo = Math.Clamp(heli.GunAmmo + amount, 0, heli.GunMaxAmmo);
    }

    #endregion

    #region Drop

    protected override void DropOut(Entity<BMHelicopterHatchComponent> hatch, EntityUid item, EntityUid user)
    {
        if (hatch.Comp.Helicopter is not { } uid || !TryComp<BMHelicopterComponent>(uid, out var heli))
            return;

        if (TerminatingOrDeleted(item) || !CanDropOut(item) || Transform(user).MapUid != heli.InteriorMap)
            return;

        if (_hands.IsHolding(user, item))
        {
            if (!_hands.TryDrop(user, item))
                return;
        }
        else if (Transform(item).MapUid != heli.InteriorMap)
        {
            return;
        }

        EjectItem(hatch, (uid, heli), item);
    }

    private void OnDoorwayCollide(Entity<BMHelicopterHatchComponent> ent, ref StartCollideEvent args)
    {
        if (args.OurFixtureId != DoorwayFixture)
            return;

        var item = args.OtherEntity;
        if (!CanDropOut(item))
            return;

        foreach (var (_, queued) in _doorwayQueue)
        {
            if (queued == item)
                return;
        }

        _doorwayQueue.Add((ent.Owner, item));
    }

    private void UpdateDoorways()
    {
        if (_doorwayQueue.Count == 0)
            return;

        var queue = _doorwayQueue.ToArray();
        _doorwayQueue.Clear();

        foreach (var (hatchUid, item) in queue)
        {
            if (TerminatingOrDeleted(hatchUid) || TerminatingOrDeleted(item)
                || !TryComp<BMHelicopterHatchComponent>(hatchUid, out var hatch)
                || hatch.Helicopter is not { } uid
                || !TryComp<BMHelicopterComponent>(uid, out var heli))
            {
                continue;
            }

            if (!CanDropOut(item) || Transform(item).ParentUid != heli.Interior)
            {
                continue;
            }

            EjectItem((hatchUid, hatch), (uid, heli), item);
        }
    }

    private void EjectItem(Entity<BMHelicopterHatchComponent> hatch, Entity<BMHelicopterComponent> ent, EntityUid item)
    {
        var heli = ent.Comp;
        if (TryComp<PullableComponent>(item, out var pullable) && pullable.BeingPulled)
            _pulling.TryStopPull(item, pullable);

        var now = Timing.CurTime;
        var airborne = IsAirborne(heli);
        var level = airborne ? Math.Clamp(GetFlightLevel(heli, now), 0f, HighLevel) : 0f;
        var scatter = 0.2f + 0.3f * level;
        var local = DoorPoint(heli, hatch.Comp.Side, 0.6f)
                    + new Vector2(_random.NextFloat(-scatter, scatter), _random.NextFloat(-scatter, scatter));
        var target = _transform.ToMapCoordinates(new EntityCoordinates(ent.Owner, local));

        if (airborne && TryComp<PhysicsComponent>(ent.Owner, out var heliBody))
            target = target.Offset(heliBody.LinearVelocity * (0.25f + 0.2f * level));

        _audio.PlayPvs(heli.DropSound, hatch);

        Teleport(item, target, false);
        if (TryComp<PhysicsComponent>(item, out var body))
        {
            _physics.SetLinearVelocity(item, Vector2.Zero, body: body);
            _physics.SetAngularVelocity(item, 0f, body: body);
        }

        if (FindLandingSpot(item, 3) is { } spot)
            Teleport(item, spot, false);

        _audio.PlayPvs(airborne ? heli.DropLandSound : heli.DropSound, item);
    }

    #endregion
}
