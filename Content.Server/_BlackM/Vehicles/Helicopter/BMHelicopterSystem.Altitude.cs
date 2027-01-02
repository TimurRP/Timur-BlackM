using Content.Shared._BlackM.Vehicles.Helicopter;
using Content.Shared.Explosion;
using Content.Shared.Eye;
using Robust.Server.GameObjects;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Server._BlackM.Vehicles.Helicopter;

public sealed partial class BMHelicopterSystem
{
    [Dependency] private VisibilitySystem _visibility = default!;

    private static readonly TimeSpan SubscriptionRefreshRate = TimeSpan.FromSeconds(0.25);

    #region Altitude

    private static void ResetClimb(BMHelicopterComponent heli)
    {
        heli.ClimbFrom = LowLevel;
        heli.ClimbTo = LowLevel;
        heli.ClimbDuration = 0f;
    }

    private void StartClimb(Entity<BMHelicopterComponent> ent, float target)
    {
        if (ent.Comp.State != BMHelicopterState.Flying)
            return;

        var now = Timing.CurTime;
        var current = GetFlightLevel(ent.Comp, now);
        target = Math.Clamp(target, LowLevel, HighLevel);

        ent.Comp.ClimbFrom = current;
        ent.Comp.ClimbTo = target;
        ent.Comp.ClimbStart = now;
        ent.Comp.ClimbDuration = Math.Abs(target - current) * ent.Comp.ClimbTime;
        if (ent.Comp.ClimbDuration < 0.05f)
        {
            ent.Comp.ClimbFrom = target;
            ent.Comp.ClimbDuration = 0f;
        }

        if (target < HighLevel)
            SetHidden(ent, false);

        Dirty(ent);
        SyncAltitudeAction(ent);
        RefreshAirViews(ent);

        if (ent.Comp.ClimbDuration <= 0f)
            OnClimbFinished(ent);
    }

    private void UpdateClimb(Entity<BMHelicopterComponent> ent, TimeSpan now)
    {
        if (ent.Comp.ClimbDuration <= 0f)
            return;

        if (now < ent.Comp.ClimbStart + TimeSpan.FromSeconds(ent.Comp.ClimbDuration))
            return;

        ent.Comp.ClimbFrom = ent.Comp.ClimbTo;
        ent.Comp.ClimbDuration = 0f;
        Dirty(ent);
        OnClimbFinished(ent);
    }

    private void OnClimbFinished(Entity<BMHelicopterComponent> ent)
    {
        var pilot = ent.Comp.Pilot;

        if (ent.Comp.ClimbTo >= HighLevel - 0.01f)
        {
            SetHidden(ent, true);
            if (pilot != null)
                _popup.PopupEntity(Loc.GetString("bm-heli-high-reached"), pilot.Value, pilot.Value);
            return;
        }

        if (ent.Comp.PendingEmergency)
        {
            StartLanding(ent);
            return;
        }

        if (!ent.Comp.PendingLanding)
        {
            if (pilot != null)
                _popup.PopupEntity(Loc.GetString("bm-heli-low-reached"), pilot.Value, pilot.Value);
            return;
        }

        ent.Comp.PendingLanding = false;
        if (!CanLandHere(ent))
        {
            if (pilot != null)
                _popup.PopupEntity(Loc.GetString("bm-heli-cant-land"), pilot.Value, pilot.Value);
            return;
        }

        StartLanding(ent);
        if (pilot != null)
            _popup.PopupEntity(Loc.GetString("bm-heli-landing"), pilot.Value, pilot.Value);
    }

    private void OnAltitudeAction(Entity<BMHelicopterComponent> ent, ref BMHelicopterAltitudeActionEvent args)
    {
        if (args.Handled || ent.Comp.Pilot != args.Performer)
            return;

        args.Handled = true;
        var user = args.Performer;

        if (ent.Comp.State != BMHelicopterState.Flying)
        {
            var msg = IsAirborne(ent.Comp) ? "bm-heli-altitude-wait" : "bm-heli-altitude-ground";
            _popup.PopupEntity(Loc.GetString(msg), user, user);
            SyncAltitudeAction(ent);
            return;
        }

        ent.Comp.PendingLanding = false;

        if (IsGoingHigh(ent.Comp))
        {
            StartClimb(ent, LowLevel);
            _popup.PopupEntity(Loc.GetString("bm-heli-descending"), user, user);
        }
        else
        {
            StartClimb(ent, HighLevel);
            _popup.PopupEntity(Loc.GetString("bm-heli-climbing"), user, user);
        }
    }

    private void SyncAltitudeAction(Entity<BMHelicopterComponent> ent)
    {
        if (ent.Comp.Pilot is not { } pilot || ent.Comp.AltitudeAction == null)
            return;

        foreach (var action in ent.Comp.PilotActions)
        {
            if (MetaData(action).EntityPrototype?.ID != ent.Comp.AltitudeAction.Value.Id)
                continue;

            _actions.SetToggled(action, IsGoingHigh(ent.Comp));
        }
    }

    private void OnExplosionResistance(Entity<BMHelicopterComponent> ent, ref GetExplosionResistanceEvent args)
    {
        if (ent.Comp.State == BMHelicopterState.Flying && GetFlightLevel(ent.Comp, Timing.CurTime) > LowLevel + 0.5f)
            args.DamageCoefficient = 0f;
    }

    #endregion

    #region Visibility

    private void SetHidden(Entity<BMHelicopterComponent> ent, bool hidden)
    {
        if (ent.Comp.Hidden == hidden)
            return;

        ent.Comp.Hidden = hidden;
        var vis = EnsureComp<VisibilityComponent>(ent);
        var layer = hidden ? (ushort) BMHelicopterVisibility.Layer : (ushort) VisibilityFlags.Normal;
        _visibility.SetLayer((ent.Owner, vis), layer);
    }

    private void OnHeliGetVisMask(Entity<BMHelicopterComponent> ent, ref GetVisMaskEvent args)
    {
        args.VisibilityMask |= BMHelicopterVisibility.Layer;
    }

    private void OnSpotterGetVisMask(Entity<BMHelicopterSpotterComponent> ent, ref GetVisMaskEvent args)
    {
        if (ent.Comp.Helicopters.Count > 0)
            args.VisibilityMask |= BMHelicopterVisibility.Layer;
    }

    private void UpdateHeliEye(Entity<BMHelicopterComponent> ent)
    {
        var eye = EnsureComp<EyeComponent>(ent);
        var scale = !IsAirborne(ent.Comp) ? 1.2f : IsGoingHigh(ent.Comp) ? ent.Comp.HighPvsScale : ent.Comp.AirbornePvsScale;
        _eye.SetPvsScale((ent.Owner, eye), scale);
        _eye.SetDrawFov(ent, false, eye);
        _eye.RefreshVisibilityMask(ent.Owner);
    }

    #endregion

    #region Subscriptions

    private void UpdateSubscriptions(Entity<BMHelicopterComponent> ent, TimeSpan now)
    {
        if (now < ent.Comp.NextSubscriptionRefresh)
            return;

        ent.Comp.NextSubscriptionRefresh = now + SubscriptionRefreshRate;
        RefreshSubscriptions(ent);
    }

    private void RefreshSubscriptions(Entity<BMHelicopterComponent> ent)
    {
        var wantedSessions = new HashSet<ICommonSession>();
        var wantedSpotters = new HashSet<EntityUid>();

        if (!TerminatingOrDeleted(ent) && ent.Comp.InteriorMap is { } map && !TerminatingOrDeleted(map))
        {
            var actors = EntityQueryEnumerator<ActorComponent, TransformComponent>();
            while (actors.MoveNext(out var uid, out var actor, out var xform))
            {
                if (xform.MapUid != map)
                    continue;

                wantedSessions.Add(actor.PlayerSession);
                wantedSpotters.Add(uid);
            }
        }

        if (!TerminatingOrDeleted(ent))
        {
            foreach (var viewer in ent.Comp.Viewers)
            {
                if (TerminatingOrDeleted(viewer))
                    continue;

                wantedSpotters.Add(viewer);
                if (TryComp<ActorComponent>(viewer, out var actor))
                    wantedSessions.Add(actor.PlayerSession);
            }
        }

        foreach (var session in new List<ICommonSession>(ent.Comp.Subscribed))
        {
            if (wantedSessions.Contains(session))
                continue;

            ent.Comp.Subscribed.Remove(session);
            _viewSubscriber.RemoveViewSubscriber(ent.Owner, session);
        }

        foreach (var session in wantedSessions)
        {
            if (session.Status == SessionStatus.Disconnected)
                continue;

            ent.Comp.Subscribed.Add(session);
            _viewSubscriber.AddViewSubscriber(ent.Owner, session);
        }

        foreach (var spotter in new List<EntityUid>(ent.Comp.Spotters))
        {
            if (wantedSpotters.Contains(spotter))
                continue;

            ent.Comp.Spotters.Remove(spotter);
            RemoveSpotter(spotter, ent.Owner);
        }

        foreach (var spotter in wantedSpotters)
        {
            if (ent.Comp.Spotters.Add(spotter))
                AddSpotter(spotter, ent.Owner);
        }
    }

    private void ClearSubscriptions(Entity<BMHelicopterComponent> ent)
    {
        foreach (var session in ent.Comp.Subscribed)
        {
            _viewSubscriber.RemoveViewSubscriber(ent.Owner, session);
        }

        ent.Comp.Subscribed.Clear();

        foreach (var spotter in ent.Comp.Spotters)
        {
            RemoveSpotter(spotter, ent.Owner);
        }

        ent.Comp.Spotters.Clear();
    }

    private void AddSpotter(EntityUid who, EntityUid heli)
    {
        if (TerminatingOrDeleted(who))
            return;

        var spotter = EnsureComp<BMHelicopterSpotterComponent>(who);
        if (spotter.Helicopters.Add(heli) && spotter.Helicopters.Count == 1)
            _eye.RefreshVisibilityMask(who);
    }

    private void RemoveSpotter(EntityUid who, EntityUid heli)
    {
        if (TerminatingOrDeleted(who) || !TryComp<BMHelicopterSpotterComponent>(who, out var spotter))
            return;

        if (!spotter.Helicopters.Remove(heli) || spotter.Helicopters.Count > 0)
            return;

        RemComp<BMHelicopterSpotterComponent>(who);
        _eye.RefreshVisibilityMask(who);
    }

    #endregion
}

[RegisterComponent]
public sealed partial class BMHelicopterSpotterComponent : Component
{
    [ViewVariables]
    public HashSet<EntityUid> Helicopters = new();
}
