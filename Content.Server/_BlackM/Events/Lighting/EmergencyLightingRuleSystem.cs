using Content.Server._BlackM.Ams;
using Content.Server.Light.Components;
using Content.Server.Light.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Server.StationEvents.Components;
using Content.Server.StationEvents.Events;
using Content.Shared._BlackM.Effects.Bloom;
using Content.Shared._BlackM.Events.Lighting;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Light.Components;
using Content.Shared.Station.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Player;

namespace Content.Server._BlackM.Events.Lighting;

public sealed partial class EmergencyLightingRuleSystem : StationEventSystem<EmergencyLightingRuleComponent>
{
    [Dependency] private SharedPointLightSystem _pointLight = default!;
    [Dependency] private PoweredLightSystem _poweredLight = default!;

    private readonly List<EntityUid> _stale = new();
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(1);

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(PoweredLightSystem));
        UpdatesAfter.Add(typeof(EmergencyLightSystem));
        UpdatesAfter.Add(typeof(ApcSystem));
        UpdatesAfter.Add(typeof(AmsSystem));
        SubscribeLocalEvent<EmergencyLightingRuleComponent, ComponentShutdown>(OnRuleShutdown);
        SubscribeLocalEvent<EmergencyLightingFixtureComponent, ComponentShutdown>(OnFixtureShutdown);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundCleanup);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
    }

    protected override void Added(Entity<EmergencyLightingRuleComponent, GameRuleComponent> ent, ref GameRuleAddedEvent args)
    {
        AdminLogManager.Add(LogType.EventAnnounced, $"Emergency lighting event added: {ToPrettyString(ent)}");
    }

    protected override void Started(Entity<EmergencyLightingRuleComponent, GameRuleComponent> ent, ref GameRuleStartedEvent args)
    {
        base.Started(ent, ref args);
        if (!Station.TryGetRandomStation<StationEventEligibleComponent>(out var station, IsAvailable) &&
            !Station.TryGetRandomStation<StationEventEligibleComponent>(out station))
        {
            ForceEndSelf((ent.Owner, ent.Comp2));
            return;
        }

        var stationUid = station.Value.Owner;
        var alreadyActive = !IsAvailable(stationUid);
        ent.Comp1.Station = stationUid;
        RefreshFixtures(ent.Owner, ent.Comp1, stationUid);

        if (alreadyActive)
            return;

        if (ent.Comp1.Fixtures.Count == 0)
        {
            ForceEndSelf((ent.Owner, ent.Comp2));
            return;
        }

        if (!TryComp<StationEventComponent>(ent, out var stationEvent))
            return;

        var players = Filter.Empty().AddWhere(GameTicker.UserHasJoinedGame);
        if (stationEvent.StartAnnouncement != null)
            ChatSystem.DispatchBlackMStationRuleAnnouncement(players, ent.Owner, Loc.GetString(stationEvent.StartAnnouncement), stationEvent.StartAnnouncementColor, completed: false);

        ChatSystem.PlayBlackMAnnouncementSound(stationEvent.StartAudio, players);
    }

    private bool IsAvailable(EntityUid station)
    {
        var rules = QueryActiveRules();
        while (rules.MoveNext(out _, out var rule, out _, out _))
        {
            if (rule.Station == station)
                return false;
        }

        return true;
    }

    private bool IsStationFixture(EntityUid uid, TransformComponent xform, EntityUid station)
    {
        return xform.Anchored &&
               xform.GridUid is { } grid &&
               TryComp<StationMemberComponent>(grid, out var member) &&
               member.Station == station &&
               (HasComp<BloomLightMarkerComponent>(uid) ||
                HasComp<PoweredLightComponent>(uid) ||
                HasComp<EmergencyLightComponent>(uid));
    }

    private void RefreshFixtures(EntityUid rule, EmergencyLightingRuleComponent component, EntityUid station)
    {
        component.NextRefresh = Timing.CurTime + RefreshInterval;
        var query = EntityQueryEnumerator<PointLightComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var light, out var xform))
        {
            if (TerminatingOrDeleted(uid) || !IsStationFixture(uid, xform, station))
                continue;

            if (TryComp<EmergencyLightingFixtureComponent>(uid, out var existing))
            {
                if (existing.Rule == rule)
                    component.Fixtures.Add(uid);
                continue;
            }

            var fixture = AddComp<EmergencyLightingFixtureComponent>(uid);
            fixture.Rule = rule;
            fixture.NativeColor = light.Color;
            fixture.NativeEnergy = light.Energy;
            fixture.AppliedEnergy = MathF.Min(light.Energy, EmergencyLightingFixtureComponent.EnergyLimit);
            component.Fixtures.Add(uid);
            Apply(uid, fixture, light);
        }
    }

    protected override void ActiveTick(EntityUid uid, EmergencyLightingRuleComponent component, GameRuleComponent gameRule, float frameTime)
    {
        base.ActiveTick(uid, component, gameRule, frameTime);
        if (component.Station is not { } station || TerminatingOrDeleted(station))
        {
            ForceEndSelf((uid, gameRule));
            return;
        }

        if (Timing.CurTime >= component.NextRefresh)
            RefreshFixtures(uid, component, station);

        _stale.Clear();
        foreach (var fixtureUid in component.Fixtures)
        {
            if (TerminatingOrDeleted(fixtureUid) ||
                !TryComp<EmergencyLightingFixtureComponent>(fixtureUid, out var fixture) ||
                fixture.Rule != uid ||
                !TryComp<PointLightComponent>(fixtureUid, out var light) ||
                !TryComp(fixtureUid, out TransformComponent? xform) ||
                !IsStationFixture(fixtureUid, xform, station))
            {
                _stale.Add(fixtureUid);
                continue;
            }

            Apply(fixtureUid, fixture, light);
        }

        foreach (var stale in _stale)
        {
            ReleaseFixture(uid, stale);
            component.Fixtures.Remove(stale);
        }
    }

    private void CaptureNative(EntityUid uid, EmergencyLightingFixtureComponent fixture, PointLightComponent light)
    {
        fixture.NativeColor = fixture.GetUnderlyingColor(light.Color);
        fixture.NativeEnergy = fixture.GetUnderlyingEnergy(light.Energy);

        if (TryComp<PoweredLightComponent>(uid, out var powered) &&
            powered.CurrentLit &&
            _poweredLight.GetBulb(uid, powered) is { } bulbUid &&
            TryComp<LightBulbComponent>(bulbUid, out var bulb) &&
            bulb.State == LightBulbState.Normal)
        {
            if (fixture.LastLitBulb != bulbUid)
            {
                fixture.NativeColor = bulb.Color;
                fixture.NativeEnergy = bulb.LightEnergy;
            }

            fixture.LastLitBulb = bulbUid;
        }
        else
        {
            fixture.LastLitBulb = null;
        }
    }

    private void Apply(EntityUid uid, EmergencyLightingFixtureComponent fixture, PointLightComponent light)
    {
        CaptureNative(uid, fixture, light);
        fixture.AppliedEnergy = MathF.Min(fixture.NativeEnergy, EmergencyLightingFixtureComponent.EnergyLimit);
        _pointLight.SetColor(uid, EmergencyLightingFixtureComponent.Tint, light);
        _pointLight.SetEnergy(uid, fixture.AppliedEnergy, light);
    }

    protected override void Ended(Entity<EmergencyLightingRuleComponent> rule, ref GameRuleEndedEvent args)
    {
        var inRound = GameTicker.RunLevel == GameRunLevel.InRound;
        var removed = ReleaseRule(rule.Owner, rule.Comp, inRound);
        if (removed && inRound)
            base.Ended(rule, ref args);
        else
            AdminLogManager.Add(LogType.EventStopped, $"Event ended: {ToPrettyString(rule)}");
    }

    private void OnRuleShutdown(Entity<EmergencyLightingRuleComponent> ent, ref ComponentShutdown args)
    {
        ReleaseRule(ent.Owner, ent.Comp);
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent args)
    {
        if (args.New != GameRunLevel.PostRound)
            return;

        var rules = new List<EntityUid>();
        var query = QueryAllRules();
        while (query.MoveNext(out var uid, out _, out _))
            rules.Add(uid);

        foreach (var uid in rules)
            GameTicker.EndGameRule(uid);
    }


    private void OnRoundCleanup(RoundRestartCleanupEvent args)
    {
        var query = AllEntityQuery<EmergencyLightingRuleComponent>();
        while (query.MoveNext(out var uid, out var rule))
            ReleaseRule(uid, rule, transfer: false);
    }

    private bool ReleaseRule(EntityUid uid, EmergencyLightingRuleComponent rule, bool transfer = true)
    {
        EntityUid? successorUid = null;
        EmergencyLightingRuleComponent? successor = null;

        if (transfer && rule.Station is { } station && !TerminatingOrDeleted(station))
        {
            var rules = QueryActiveRules();
            while (rules.MoveNext(out var otherUid, out var other, out _, out _))
            {
                if (otherUid == uid || other.Station != station || TerminatingOrDeleted(otherUid))
                    continue;

                successorUid = otherUid;
                successor = other;
                break;
            }
        }

        var removed = false;
        foreach (var fixtureUid in rule.Fixtures)
        {
            if (successorUid is { } next &&
                successor != null &&
                rule.Station is { } ownerStation &&
                !TerminatingOrDeleted(fixtureUid) &&
                TryComp<EmergencyLightingFixtureComponent>(fixtureUid, out var fixture) &&
                fixture.Rule == uid &&
                HasComp<PointLightComponent>(fixtureUid) &&
                TryComp(fixtureUid, out TransformComponent? xform) &&
                IsStationFixture(fixtureUid, xform, ownerStation))
            {
                fixture.Rule = next;
                successor.Fixtures.Add(fixtureUid);
            }
            else
            {
                removed |= ReleaseFixture(uid, fixtureUid);
            }
        }

        rule.Fixtures.Clear();
        rule.Station = null;
        return successor == null && removed;
    }

    private bool ReleaseFixture(EntityUid rule, EntityUid uid)
    {
        if (TerminatingOrDeleted(uid) ||
            !TryComp<EmergencyLightingFixtureComponent>(uid, out var fixture) ||
            fixture.Rule != rule)
            return false;

        var restored = HasComp<PointLightComponent>(uid);
        RemComp<EmergencyLightingFixtureComponent>(uid);
        return restored;
    }

    private void OnFixtureShutdown(Entity<EmergencyLightingFixtureComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent.Owner) || !TryComp<PointLightComponent>(ent.Owner, out var light))
            return;

        CaptureNative(ent.Owner, ent.Comp, light);
        _pointLight.SetColor(ent.Owner, ent.Comp.NativeColor, light);
        _pointLight.SetEnergy(ent.Owner, ent.Comp.NativeEnergy, light);
    }
}
