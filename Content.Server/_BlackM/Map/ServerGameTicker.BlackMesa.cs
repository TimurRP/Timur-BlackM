using Content.Shared.GameTicking.Prototypes;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Server.GameTicking;

public sealed partial class ServerGameTicker
{
    private static readonly ProtoId<GamePresetPrototype> BlackMesaPreset = "BlackM";
    private static readonly ProtoId<GameMapPrototype> BlackMesaMap = "bmesamonorail";

    internal static bool IsBlackMesaMap(GameMapPrototype? map) => map?.ID == BlackMesaMap.Id;

    internal bool IsBlackMesaRound => IsBlackMesaMap(_gameMapManager.GetSelectedMap());

    private GamePresetPrototype ResolveStationPreset(GamePresetPrototype requested)
    {
        if (requested.ID == "Sandbox" || requested.ID == BlackMesaPreset.Id)
            return requested;

        if (_gameMapManager.GetSelectedMap() == null)
            _gameMapManager.SelectMapByConfigRules();

        return IsBlackMesaRound ? ProtoMan.Index(BlackMesaPreset) : requested;
    }
}
