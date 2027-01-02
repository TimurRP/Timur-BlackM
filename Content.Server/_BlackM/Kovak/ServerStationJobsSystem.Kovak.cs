using System.Linq;
using Content.Shared._BlackM.Kovak;
using Content.Shared.Station.Components;

namespace Content.Server.Station.Systems;

public sealed partial class ServerStationJobsSystem
{
    internal void ApplyCanonicalKovakJobs(Entity<StationJobsComponent> station)
    {
        var comp = station.Comp;
        var setup = comp.SetupAvailableJobs
            .Where(x => !KovakScenarioRoles.IsHiddenJob(x.Key))
            .ToDictionary(x => x.Key, x => x.Value);
        var jobs = comp.JobList
            .Where(x => !KovakScenarioRoles.IsHiddenJob(x.Key))
            .ToDictionary(x => x.Key, x => x.Value);

        if (setup.Count == comp.SetupAvailableJobs.Count &&
            jobs.Count == comp.JobList.Count)
            return;

        comp.SetupAvailableJobs = setup;
        comp.JobList = jobs;

        comp.MidRoundTotalJobs = setup.Values.Select(x => Math.Max(x[1], 0)).Sum();
        comp.TotalJobs = jobs.Values.Select(x => x ?? 0).Sum();
        comp.OverflowJobs = setup.Where(x => x.Value[0] < 0).Select(x => x.Key).ToHashSet();
        UpdateJobsAvailable();
    }
}
