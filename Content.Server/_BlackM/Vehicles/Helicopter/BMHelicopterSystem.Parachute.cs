using System.Numerics;
using Content.Shared._BlackM.Vehicles.Helicopter;
using Content.Shared.Buckle.Components;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.Server._BlackM.Vehicles.Helicopter;

public sealed partial class BMHelicopterSystem
{
    protected override void Jump(Entity<BMHelicopterHatchComponent> hatch, EntityUid user)
    {
        if (hatch.Comp.Helicopter is not { } uid || !TryComp<BMHelicopterComponent>(uid, out var heli))
            return;

        if (heli.State != BMHelicopterState.Flying || GetSpeed(uid) > heli.JumpMaxSpeed)
        {
            JumpRefused(hatch, user, heli.State);
            return;
        }

        if (HasComp<BMParachutingComponent>(user)
            || Transform(user).MapUid != heli.InteriorMap
            || TerminatingOrDeleted(user))
        {
            return;
        }

        if (TryComp<BuckleComponent>(user, out var buckle) && buckle.Buckled && !_buckle.TryUnbuckle(user, user, true))
            return;

        StopPeek(user);
        OpenHatch(hatch, hatch.Comp);
        _audio.PlayPvs(heli.JumpSound, hatch);

        var now = Timing.CurTime;
        var level = Math.Clamp(GetFlightLevel(heli, now) - LowLevel, 0f, 1f);
        var exit = _transform.ToMapCoordinates(new EntityCoordinates(uid, DoorPoint(heli, hatch.Comp.Side, 0.9f)));

        Teleport(user, exit, false);

        var drift = TryComp<PhysicsComponent>(uid, out var heliBody) ? heliBody.LinearVelocity * heli.ParachuteInherit : Vector2.Zero;

        var chute = EnsureComp<BMParachutingComponent>(user);
        chute.Start = now;
        chute.Duration = heli.ParachuteTimeLow + (heli.ParachuteTimeHigh - heli.ParachuteTimeLow) * level;
        chute.Height = heli.ParachuteHeightLow + (heli.ParachuteHeightHigh - heli.ParachuteHeightLow) * level;
        chute.Drift = drift;
        chute.SteerSpeed = heli.ParachuteSteer;
        chute.Helicopter = uid;
        chute.SearchRadius = heli.ParachuteSearchRadius;
        chute.LandSound = heli.ParachuteLandSound;
        chute.Landed = false;
        Dirty(user, chute);

        if (TryComp<PhysicsComponent>(user, out var body))
        {
            _physics.SetBodyStatus(user, body, BodyStatus.InAir);
            _physics.SetLinearVelocity(user, drift, body: body);
        }

        _audio.PlayPvs(heli.ParachuteOpenSound, user);
        _popup.PopupEntity(Loc.GetString("bm-heli-jumped"), user, user, PopupType.Medium);
        RefreshSubscriptions((uid, heli));
    }

    protected override void JumpRefused(Entity<BMHelicopterHatchComponent> hatch, EntityUid user, BMHelicopterState state)
    {
        var msg = state == BMHelicopterState.Flying ? "bm-heli-jump-too-fast" : "bm-heli-jump-wait";
        _popup.PopupEntity(Loc.GetString(msg), user, user, PopupType.SmallCaution);
    }

    private void UpdateParachuters(TimeSpan now)
    {
        var landed = new List<(EntityUid Uid, BMParachutingComponent Comp)>();
        var query = EntityQueryEnumerator<BMParachutingComponent>();
        while (query.MoveNext(out var uid, out var chute))
        {
            if (chute.Landed || GetParachuteProgress(chute, now) < 1f)
                continue;

            landed.Add((uid, chute));
        }

        foreach (var (uid, chute) in landed)
        {
            Land(uid, chute);
        }
    }

    private void Land(EntityUid uid, BMParachutingComponent chute)
    {
        chute.Landed = true;
        Dirty(uid, chute);

        if (TryComp<PhysicsComponent>(uid, out var body))
        {
            _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);
            _physics.SetBodyStatus(uid, body, BodyStatus.OnGround);
        }

        var xform = Transform(uid);
        if (xform.MapID != MapId.Nullspace && FindLandingSpot(uid, chute.SearchRadius) is { } spot)
            Teleport(uid, spot, false);

        _audio.PlayPvs(chute.LandSound, uid);
        _popup.PopupEntity(Loc.GetString("bm-heli-landed-chute"), uid, uid);
        RemCompDeferred<BMParachutingComponent>(uid);
    }

    private void OnParachuteShutdown(Entity<BMParachutingComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Landed || TerminatingOrDeleted(ent))
            return;

        ent.Comp.Landed = true;
        if (TryComp<PhysicsComponent>(ent, out var body))
        {
            _physics.SetLinearVelocity(ent, Vector2.Zero, body: body);
            _physics.SetBodyStatus(ent, body, BodyStatus.OnGround);
        }
    }
}
