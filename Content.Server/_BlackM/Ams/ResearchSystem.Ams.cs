using Content.Server.Chat.Systems;
using Content.Shared.Research.Prototypes;
using Content.Shared.Station.Systems;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130
namespace Content.Server.Research.Systems;

public sealed partial class ResearchSystem
{
    [Dependency] private StationSystem _amsRewardStation = default!;
    [Dependency] private ChatSystem _amsRewardChat = default!;

    private static readonly ProtoId<TechnologyPrototype> AmsPartsResearch = "AmsPartsResearch";
    private static readonly EntProtoId AmsCore = "AmsPartCore";

    private void OnAmsTechnologyUnlocked(EntityUid console, TechnologyPrototype technology)
    {
        if (technology.ID != AmsPartsResearch.Id)
            return;

        SpawnNextToOrDrop(AmsCore, console);
        if (_amsRewardStation.GetOwningStation(console) is { } station)
        {
            _amsRewardChat.DispatchStationAnnouncement(station,
                Loc.GetString("ams-parts-research-reward-announcement"), Name(console), playDefaultSound: true);
        }
    }
}
