using Content.Server.GameTicking;
using Content.Shared.GameTicking.Events;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Utility;

namespace Content.Server._BlackM.Map;

public sealed partial class BMapLoaderSystem : EntitySystem
{
    [Dependency] private MapLoaderSystem _mapLoader = default!;
    [Dependency] private ServerGameTicker _ticker = default!;

    private static readonly ResPath HecuPath = new("/Maps/_BlackM/HecuMap/hecuspawnmap.yml");
    private static readonly ResPath EvacPath = new("/Maps/_BlackM/evacmap.yml");

    private EntityUid? _hecuMap;
    private EntityUid? _evacMap;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);
    }

    private void OnRoundStarting(RoundStartingEvent args)
    {
        if (!_ticker.IsBlackMesaRound)
            return;

        EnsureLoaded(HecuPath, ref _hecuMap);
        EnsureLoaded(EvacPath, ref _evacMap);
    }

    private void EnsureLoaded(ResPath path, ref EntityUid? loadedMap)
    {
        if (loadedMap is { } existing && !TerminatingOrDeleted(existing))
            return;

        loadedMap = null;
        try
        {
            var options = new DeserializationOptions { InitializeMaps = true, PauseMaps = false };
            if (!_mapLoader.TryLoadMap(path, out var map, out var grids, options))
            {
                Log.Error($"Unable to load auxiliary Black Mesa map {path}; round start will continue.");
                return;
            }

            if (grids.Count == 0)
            {
                QueueDel(map.Value.Owner);
                Log.Error($"Auxiliary Black Mesa map {path} contains no grids; discarded it.");
                return;
            }

            loadedMap = map.Value.Owner;
        }
        catch (Exception e)
        {
            Log.Error($"Exception loading auxiliary Black Mesa map {path}: {e}");
        }
    }
}
