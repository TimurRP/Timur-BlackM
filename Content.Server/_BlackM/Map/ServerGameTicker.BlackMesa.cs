using Content.Shared.GameTicking.Prototypes;
using Content.Shared.Maps;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Server.GameTicking;

public sealed partial class ServerGameTicker
{
    private static readonly ProtoId<GamePresetPrototype> BlackMesaPreset = "BlackM";
    private static readonly ProtoId<GameMapPrototype> BlackMesaMap = "bmesamonorail";
    private static readonly ProtoId<GameMapPrototype> BlackMesaDevMap = "BlackMDev";

    internal static bool IsBlackMesaMap(GameMapPrototype? map) => map?.ID == BlackMesaMap.Id;

    internal bool IsBlackMesaRound => IsBlackMesaMap(_gameMapManager.GetSelectedMap());

    private bool SuppressBlackMesaArrivalAnnouncement(EntityUid station)
        => TryComp(station, out MetaDataComponent? metadata) && metadata.EntityPrototype?.ID == "BlackMesaStation";

    private ProtoId<JobPrototype>? GetBlackMesaDevOverflowJob(EntityUid station, HashSet<ProtoId<JobPrototype>> restrictedRoles)
    {
        if (LobbyEnabled || station == EntityUid.Invalid || _gameMapManager.GetSelectedMap()?.ID != BlackMesaDevMap.Id)
            return null;

        foreach (var job in _stationJobs.GetOverflowJobs(station))
        {
            if (!restrictedRoles.Contains(job))
                return job;
        }

        return null;
    }

    private GamePresetPrototype ResolveStationPreset(GamePresetPrototype requested)
    {
        if (requested.ID == "Sandbox" || requested.ID == BlackMesaPreset.Id)
            return requested;

        if (_gameMapManager.GetSelectedMap() == null)
            _gameMapManager.SelectMapByConfigRules();

        return IsBlackMesaRound ? ProtoMan.Index(BlackMesaPreset) : requested;
    }
}
