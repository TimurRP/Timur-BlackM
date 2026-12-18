using Content.Server.Atmos.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Robust.Shared.Map.Components;

namespace Content.Server.Atmos.EntitySystems;

public sealed partial class AtmosphereSystem
{
    public void PrimeNoSpaceGridAir(EntityUid gridUid, GasMixture mixture, float fillBelowPressure)
    {
        if (!TryComp<GridAtmosphereComponent>(gridUid, out var atmosphere) ||
            !TryComp<GasTileOverlayComponent>(gridUid, out var visuals) ||
            !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        var transform = Transform(gridUid);
        if (!TryComp<MapAtmosphereComponent>(transform.MapUid, out var mapAtmos))
            return;

        var entity = new Entity<GridAtmosphereComponent, GasTileOverlayComponent, MapGridComponent, TransformComponent>(
            gridUid, atmosphere, visuals, grid, transform);
        var volume = GetVolumeForTiles(grid);
        var gridAir = mixture;
        if (mixture.Volume != volume)
        {
            gridAir = mixture.Clone();
            gridAir.Volume = volume;
            gridAir.Multiply(volume / mixture.Volume);
        }

        var tiles = _map.GetAllTiles(gridUid, grid);
        while (tiles.MoveNext(out var tileRef))
        {
            var tile = GetOrNewTile(gridUid, atmosphere, tileRef.Value.GridIndices);
            if (tile.Air is not { } existing || existing.Pressure < fillBelowPressure ||
                atmosphere.InvalidatedCoords.Contains(tile.GridIndices))
            {
                UpdateTileData(entity, mapAtmos, tile);
                UpdateTileAir(entity, tile, volume);
            }

            if (tile.Air is not { Immutable: false } air || air.Pressure >= fillBelowPressure)
                continue;

            air.CopyFrom(gridAir);
            AddActiveTile(atmosphere, tile);
            InvalidateVisuals((gridUid, visuals), tile.GridIndices);
        }
    }
}
