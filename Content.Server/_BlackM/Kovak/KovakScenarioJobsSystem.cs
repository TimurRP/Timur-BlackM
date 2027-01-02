using Content.Server.Station.Systems;
using Content.Shared._BlackM.Kovak;
using Content.Shared.GameTicking.Events;
using Content.Shared.Station.Components;

namespace Content.Server._BlackM.Kovak;

public sealed partial class KovakScenarioJobsSystem : EntitySystem
{
    [Dependency] private KovakScenarioSystem _scenario = default!;
    [Dependency] private ServerStationJobsSystem _jobs = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);
        SubscribeLocalEvent<StationInitializedEvent>(OnStationInitialized, after: [typeof(ServerStationJobsSystem)]);
        SubscribeLocalEvent<KovakScenarioStartingGearEvent>(OnResolveGear);
    }

    private void OnRoundStarting(RoundStartingEvent ev)
    {
        _scenario.ResolveBeforeStart();
        if (!_scenario.IsCanonicalRound)
            return;

        var query = AllEntityQuery<StationJobsComponent>();
        while (query.MoveNext(out var station, out var jobs))
        {
            if (IsBlackMesaStation(station))
                _jobs.ApplyCanonicalKovakJobs((station, jobs));
        }
    }

    private void OnStationInitialized(StationInitializedEvent ev)
    {
        if (_scenario.IsCanonicalRound &&
            IsBlackMesaStation(ev.Station) &&
            TryComp<StationJobsComponent>(ev.Station, out var comp))
        {
            _jobs.ApplyCanonicalKovakJobs((ev.Station, comp));
        }
    }

    private void OnResolveGear(ref KovakScenarioStartingGearEvent ev)
    {
        if (!_scenario.IsCanonicalRound || ev.Station is not { } station || !IsBlackMesaStation(station))
            return;

        ev.StartingGear = KovakScenarioRoles.ResolveStartingGear(ev.Job, ev.StartingGear, true) ?? ev.StartingGear;
    }

    private bool IsBlackMesaStation(EntityUid station)
        => !TerminatingOrDeleted(station) && MetaData(station).EntityPrototype?.ID == "BlackMesaStation";
}
