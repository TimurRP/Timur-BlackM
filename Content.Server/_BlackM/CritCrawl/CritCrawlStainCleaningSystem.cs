using System.Linq;
using System.Numerics;
using Content.Server.Decals;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Decals;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Maps;
using Content.Shared.Popups;
using Content.Shared.Timing.Components;
using Content.Shared.Timing.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._BlackM.CritCrawl;

public sealed partial class CritCrawlStainCleaningSystem : EntitySystem
{
    private static readonly FixedPoint2 Cost = FixedPoint2.New(0.1f);
    private static readonly Vector2 CenterOffset = new(0.5f);

    [Dependency] private DecalSystem _decals = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transforms = default!;
    [Dependency] private SharedPuddleSystem _puddles = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedPopupSystem _popups = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private UseDelaySystem _delay = default!;
    [Dependency] private TurfSystem _turf = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AbsorbentComponent, AbsorbentFloorMopEvent>(OnFloorMop);
    }

    private void OnFloorMop(Entity<AbsorbentComponent> item, ref AbsorbentFloorMopEvent args)
    {
        if (args.Handled ||
            args.Target is { } target && !HasComp<MapGridComponent>(target) && !HasComp<PuddleComponent>(target) ||
            TryComp<UseDelayComponent>(item, out var delay) && _delay.IsDelayed((item.Owner, delay)))
            return;

        var coordinates = args.Coordinates;
        var nativePuddle = false;
        if (args.Target is { } puddle && TryComp<PuddleComponent>(puddle, out var puddleComp))
        {
            coordinates = Transform(puddle).Coordinates;
            if (_solutions.TryGetSolution(puddle, puddleComp.SolutionName, out _, out var liquid))
            {
                nativePuddle = liquid.Volume > FixedPoint2.Zero;
                if (item.Comp.UseAbsorberSolution &&
                    liquid.Volume > liquid.GetTotalPrototypeQuantity(_puddles.GetAbsorbentReagents(liquid)))
                    return;
            }
        }
        if (!coordinates.IsValid(EntityManager) || _transforms.GetGrid(coordinates) is not { } grid ||
            !TryComp<MapGridComponent>(grid, out var mapGrid) ||
            !_maps.TryGetTileRef(grid, mapGrid, coordinates, out var tile) || _turf.IsSpace(tile))
            return;

        var stains = FindStains(tile, mapGrid);
        if (stains.Count == 0 ||
            !_solutions.TryGetSolution(item.Owner, item.Comp.SolutionName, out var solution))
            return;

        var solvent = _puddles.GetAbsorbentReagents(solution.Value.Comp.Solution);
        var available = item.Comp.UseAbsorberSolution
            ? FixedPoint2.Min(item.Comp.PickupAmount, solution.Value.Comp.Solution.GetTotalPrototypeQuantity(solvent))
            : Cost * stains.Count;
        if (available < Cost)
        {
            if (args.Target is not { } dampTile || !HasComp<PuddleComponent>(dampTile))
            {
                _popups.PopupEntity(Loc.GetString("mopping-system-no-water", ("used", item.Owner)), item.Owner, args.User);
                args.Handled = true;
            }
            return;
        }

        var used = RemoveStains(tile, mapGrid, stains, available);
        if (used == FixedPoint2.Zero)
            return;

        if (item.Comp.UseAbsorberSolution)
        {
            solution.Value.Comp.Solution.SplitSolutionWithOnly(used, solvent);
            _solutions.UpdateChemicals(solution.Value);
        }

        if (nativePuddle && !item.Comp.UseAbsorberSolution)
            return;

        _audio.PlayPvs(item.Comp.PickupSound, coordinates);
        if (delay != null)
            _delay.TryResetDelay((item.Owner, delay));
        args.Handled = true;
    }

    internal FixedPoint2 WashTile(TileRef tile, FixedPoint2 available)
    {
        if (available < Cost || !TryComp<MapGridComponent>(tile.GridUid, out var grid) || _turf.IsSpace(tile))
            return FixedPoint2.Zero;

        return RemoveStains(tile, grid, FindStains(tile, grid), available);
    }

    private HashSet<(DecalIndex Index, Decal Decal)> FindStains(TileRef tile, MapGridComponent grid)
    {
        var bounds = _lookup.GetLocalBounds(tile, grid.TileSize).Enlarged(0.45f).Translated(-CenterOffset);
        var stains = _decals.GetDecalsIntersecting(tile.GridUid, bounds);
        stains.RemoveWhere(entry => !entry.Decal.Cleanable || !CritCrawlTrailSystem.IsTrailDecal(entry.Decal));
        return stains;
    }

    private FixedPoint2 RemoveStains(TileRef tile, MapGridComponent grid,
        HashSet<(DecalIndex Index, Decal Decal)> stains, FixedPoint2 available)
    {
        var center = _maps.GridTileToLocal(tile.GridUid, grid, tile.GridIndices).Position;
        var used = FixedPoint2.Zero;
        foreach (var (index, _) in stains.OrderBy(entry =>
                     Vector2.DistanceSquared(entry.Decal.Coordinates + CenterOffset, center)))
        {
            if (used + Cost > available)
                break;
            if (_decals.RemoveDecal(tile.GridUid, index))
                used += Cost;
        }
        return used;
    }
}
