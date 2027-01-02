using Content.Shared._BlackM.Kovak;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared.Station.Systems;

public sealed partial class StationSpawningSystem
{
    private StartingGearPrototype ResolveKovakStartingGear(
        ProtoId<JobPrototype>? job, EntityUid? station, ProtoId<StartingGearPrototype> original)
    {
        var ev = new KovakScenarioStartingGearEvent(job, station, original);
        RaiseLocalEvent(ref ev);
        return ProtoMan.Index(ev.StartingGear);
    }
}
