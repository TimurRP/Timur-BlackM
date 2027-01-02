using System.Numerics;
using Content.Server.Construction.Components;
using Content.Shared._BlackM.Environment;
using Content.Shared._BlackM.Vehicles.Helicopter;
using Content.Shared.Buckle.Components;
using Content.Shared.Construction.Components;
using Content.Shared.Maps;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Parallax;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._BlackM.Vehicles.Helicopter;

public sealed partial class BMHelicopterSystem
{
    private static readonly Color LightOff = Color.FromHex("#ffcf8a");
    private static readonly Color LightGround = Color.FromHex("#e6ecff");
    private static readonly Color LightAir = Color.FromHex("#ff3b2b");
    private static readonly Color LightReady = Color.FromHex("#3dff70");
    private static readonly Color LightHigh = Color.FromHex("#8a1c14");

    private static readonly Color CabinAmbient = Color.FromHex("#a9aba5");

    private static readonly Vector2[] ExitOffsets =
    {
        new(0f, 0f), new(0f, 0.7f), new(0f, -0.7f), new(0.7f, 0f), new(0.7f, 0.7f), new(0.7f, -0.7f), new(1.4f, 0f),
    };

    private const int MinX = -2, MaxX = 2, MinY = -3, MaxY = 2;
    private static readonly Vector2 HullCenter = new(0.5f, -3.25f);
    private static readonly Vector2 HatchRightCenter = new(1.75f, -0.75f);
    private static readonly Vector2 HatchLeftCenter = new(-0.75f, -0.75f);

    private static Vector2 Art(float x, float y)
    {
        return new Vector2(x * 0.5f + 0.25f, y * 0.5f + 0.25f);
    }

    private void BuildInterior(Entity<BMHelicopterComponent> ent)
    {
        var map = _maps.CreateMap(out var mapId);
        var env = new NoSpaceComponent { MapLight = CabinAmbient, Parallax = ent.Comp.LandedParallax };
        AddComp(map, env);
        _noSpace.Apply((map, env));

        var grid = _maps.CreateGridEntity(mapId);

        ent.Comp.InteriorMap = map;
        ent.Comp.Interior = grid;
        var def = (ContentTileDefinition) _tileDefs["FloorTechMaintDark"];
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = MinX; x <= MaxX; x++)
        {
            for (var y = MinY; y <= MaxY; y++)
            {
                tiles.Add((new Vector2i(x, y), new Tile(def.TileId, variant: _tiles.PickVariant(def))));
            }
        }

        _maps.SetTiles(grid.Owner, grid.Comp, tiles);

        var interior = new BMHelicopterInteriorComponent
        {
            Helicopter = ent.Owner,
            LoopSound = ent.Comp.CabinLoopSound ?? ent.Comp.LoopSound,
            LoopVolume = ent.Comp.CabinLoopVolume,
            WindSound = ent.Comp.DoorWindSound,
        };
        AddComp(grid, interior);

        PlaceAt(grid, "BlackMHelicopterCabinHull", HullCenter, Angle.Zero);
        PlaceAt(grid, "BlackMHelicopterCabinWalls", Vector2.Zero, Angle.Zero);

        foreach (var (side, proto, center) in new[] { (1, "BlackMHelicopterHatchRight", HatchRightCenter), (-1, "BlackMHelicopterHatchLeft", HatchLeftCenter) })
        {
            var hatch = PlaceAt(grid, proto, center, Angle.Zero);
            var comp = EnsureComp<BMHelicopterHatchComponent>(hatch);
            comp.Side = side;
            comp.Helicopter = ent.Owner;
            Dirty(hatch, comp);
            interior.Hatches.Add(hatch);
        }

        foreach (var (x, proto) in new[] { (-1, "BlackMHelicopterPilotSeatLeft"), (1, "BlackMHelicopterPilotSeatRight") })
        {
            var seat = PlaceAt(grid, proto, Art(x + 0.5f, 2.5f), Direction.North.ToAngle());
            EnsureComp<BMHelicopterCockpitComponent>(seat).Helicopter = ent.Owner;
            interior.Cockpits.Add(seat);
        }

        PlaceAt(grid, "BlackMHelicopterBenchLeft", Art(-0.5f, -1.5f), Direction.North.ToAngle());
        PlaceAt(grid, "BlackMHelicopterBenchCenter", Art(0.5f, -1.5f), Direction.North.ToAngle());
        PlaceAt(grid, "BlackMHelicopterBenchRight", Art(1.5f, -1.5f), Direction.North.ToAngle());

        interior.Lights.Add(PlaceAt(grid, "BlackMHelicopterCabinLight", new Vector2(0.5f, 0.5f), Angle.Zero));
        interior.Lights.Add(PlaceAt(grid, "BlackMHelicopterCabinLight", new Vector2(0.5f, -1.0f), Angle.Zero));
        PlaceAt(grid, "BlackMHelicopterPanelLight", new Vector2(0.5f, 1.85f), Angle.Zero);

        Dirty(grid, interior);
        ent.Comp.Interior = grid;
        ent.Comp.InteriorMap = map;
        SyncInterior(ent);
    }

    private EntityUid PlaceAt(Entity<MapGridComponent> grid, string proto, Vector2 local, Angle rotation)
    {
        var uid = Spawn(proto, new EntityCoordinates(grid, local));
        _transform.SetLocalRotation(uid, rotation);
        RemComp<ConstructionComponent>(uid);
        RemComp<AnchorableComponent>(uid);
        RemComp<PullableComponent>(uid);
        EnsureComp<BMHelicopterFixtureComponent>(uid);
        return uid;
    }

    private void DestroyInterior(Entity<BMHelicopterComponent> ent)
    {
        DetachInterior(ent.Comp.Interior);

        if (ent.Comp.InteriorMap is not { } map || TerminatingOrDeleted(map))
        {
            ent.Comp.Interior = null;
            ent.Comp.InteriorMap = null;
            return;
        }

        var cabin = GetCabin(ent.Comp);
        foreach (var who in cabin)
        {
            if (TryComp<BuckleComponent>(who, out var buckle) && buckle.Buckled)
                _buckle.Unbuckle((who, buckle), null);
        }

        var loose = new List<EntityUid>(cabin);
        if (ent.Comp.Interior is { } grid && !TerminatingOrDeleted(grid))
        {
            var children = Transform(grid).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (!Transform(child).Anchored && !HasComp<BMHelicopterFixtureComponent>(child) && !loose.Contains(child))
                    loose.Add(child);
            }
        }

        var target = _transform.GetMapCoordinates(ent);
        var airborne = IsAirborne(ent.Comp);
        foreach (var uid in loose)
        {
            var offset = new Vector2(_random.NextFloat(-0.8f, 0.8f), _random.NextFloat(-0.8f, 0.8f));
            Teleport(uid, target.Offset(offset), false);
            if (airborne && cabin.Contains(uid))
                _damageable.TryChangeDamage(uid, ent.Comp.OccupantCrashDamage, origin: ent.Owner);
        }

        ent.Comp.Interior = null;
        ent.Comp.InteriorMap = null;
        QueueDel(map);
    }

    private void DetachInterior(EntityUid? grid)
    {
        if (grid is not { } uid || Deleted(uid) || !TryComp<BMHelicopterInteriorComponent>(uid, out var interior))
            return;

        interior.Helicopter = null;
        interior.JumpReady = false;
        interior.State = BMHelicopterState.Off;
        Dirty(uid, interior);

        foreach (var hatch in interior.Hatches)
        {
            if (TryComp<BMHelicopterHatchComponent>(hatch, out var comp))
                comp.Helicopter = null;
        }

        foreach (var seat in interior.Cockpits)
        {
            if (TryComp<BMHelicopterCockpitComponent>(seat, out var comp))
                comp.Helicopter = null;
        }
    }

    private void SyncInterior(Entity<BMHelicopterComponent> ent)
    {
        if (ent.Comp.Interior is not { } grid || !TryComp<BMHelicopterInteriorComponent>(grid, out var interior))
            return;

        var ready = ent.Comp.State == BMHelicopterState.Flying && GetSpeed(ent) <= ent.Comp.JumpMaxSpeed;
        var dirty = interior.State != ent.Comp.State
                    || interior.StateStart != ent.Comp.StateStart
                    || interior.JumpReady != ready
                    || interior.Helicopter != ent.Owner;

        if (ready && !interior.JumpReady)
        {
            if (interior.Hatches.Count > 0)
                _audio.PlayPvs(ent.Comp.JumpReadySound, interior.Hatches[0]);

        }

        interior.State = ent.Comp.State;
        interior.StateStart = ent.Comp.StateStart;
        interior.JumpReady = ready;
        interior.Helicopter = ent.Owner;
        if (dirty)
            Dirty(grid, interior);

        var high = IsGoingHigh(ent.Comp);
        var (color, energy) = ready ? (LightReady, high ? 0.7f : 1.1f)
            : high ? (LightHigh, 0.8f)
            : IsAirborne(ent.Comp) ? (LightAir, 1f)
            : IsRunning(ent.Comp.State) ? (LightGround, 1.3f)
            : (LightOff, 0.7f);

        foreach (var lamp in interior.Lights)
        {
            if (!_light.TryGetLight(lamp, out var light) || light.Color == color && MathHelper.CloseTo(light.Energy, energy))
                continue;

            _light.SetColor(lamp, color, light);
            _light.SetEnergy(lamp, energy, light);
        }

        if (ent.Comp.InteriorMap is { } map)
        {
            var parallax = EnsureComp<ParallaxComponent>(map);
            var wanted = IsAirborne(ent.Comp) ? ent.Comp.FlightParallax : ent.Comp.LandedParallax;
            if (parallax.Parallax != wanted)
            {
                parallax.Parallax = wanted;
                Dirty(map, parallax);
            }
        }
    }

    private void Teleport(EntityUid uid, MapCoordinates target, bool bringPulled = true)
    {
        EntityUid? pulled = null;
        if (TryComp<PullerComponent>(uid, out var puller) && puller.Pulling is { } pulling
            && TryComp<PullableComponent>(pulling, out var pullable))
        {
            _pulling.TryStopPull(pulling, pullable, uid);
            if (bringPulled)
                pulled = pulling;
        }

        _transform.SetMapCoordinates(uid, target);
        _transform.AttachToGridOrMap(uid);

        if (pulled is not { } other)
            return;

        _transform.SetMapCoordinates(other, target);
        _transform.AttachToGridOrMap(other);
        _pulling.TryStartPull(uid, other);
    }

    private Vector2 DoorPoint(BMHelicopterComponent heli, int side, float extra = 0f)
    {
        return new Vector2(-side * (heli.DoorOffset + extra), heli.DoorLength);
    }

    private MapCoordinates? FindOutside(Entity<BMHelicopterComponent> heli, int side, float extra)
    {
        foreach (var offset in ExitOffsets)
        {
            var local = DoorPoint(heli.Comp, side, extra) + new Vector2(-side * offset.X, offset.Y);
            var coords = new EntityCoordinates(heli, local);
            if (IsFree(coords))
                return _transform.ToMapCoordinates(coords);
        }

        return null;
    }

    private void OpenHatch(EntityUid hatch, BMHelicopterHatchComponent comp)
    {
        comp.CloseAt = Timing.CurTime + TimeSpan.FromSeconds(1.5);
    }

    private void OpenHatchSide(Entity<BMHelicopterComponent> heli, int side)
    {
        if (heli.Comp.Interior is not { } grid || !TryComp<BMHelicopterInteriorComponent>(grid, out var interior))
            return;

        foreach (var hatch in interior.Hatches)
        {
            if (TryComp<BMHelicopterHatchComponent>(hatch, out var comp) && comp.Side == side)
                OpenHatch(hatch, comp);
        }
    }

    private void UpdateHatches(TimeSpan now)
    {
        var query = EntityQueryEnumerator<BMHelicopterHatchComponent>();
        while (query.MoveNext(out var uid, out var hatch))
        {
            if (hatch.CloseAt == TimeSpan.Zero || now < hatch.CloseAt)
                continue;

            if (IsDoorHeldOpen(hatch))
            {
                hatch.CloseAt = now + TimeSpan.FromSeconds(0.5);
                continue;
            }

            hatch.CloseAt = TimeSpan.Zero;
        }
    }

    private bool IsDoorHeldOpen(BMHelicopterHatchComponent hatch)
    {
        return hatch.Helicopter is { } uid
               && TryComp<BMHelicopterComponent>(uid, out var heli)
               && heli.Interior is { } grid
               && TryComp<BMHelicopterInteriorComponent>(grid, out var interior)
               && interior.JumpReady;
    }

    protected override void Board(Entity<BMHelicopterComponent> heli, EntityUid who, EntityUid user)
    {
        if (IsAirborne(heli.Comp) || heli.Comp.Interior is not { } grid || TerminatingOrDeleted(grid))
            return;

        var rel = _transform.GetWorldPosition(user) - _transform.GetWorldPosition(heli);
        var local = (-_transform.GetWorldRotation(heli)).RotateVec(rel);
        var side = local.X > 0 ? -1 : 1;

        var target = _transform.ToMapCoordinates(new EntityCoordinates(grid, 0.5f + side * 1.0f, 0.5f));
        Teleport(who, target, who == user);
        RefreshSubscriptions(heli);
        OpenHatchSide(heli, side);
        _audio.PlayPvs(heli.Comp.DoorSound, heli);
        _audio.PlayPvs(heli.Comp.DoorSound, who);

        _popup.PopupEntity(Loc.GetString("bm-heli-boarded"), who, who);
    }

    protected override void Disembark(Entity<BMHelicopterHatchComponent> hatch, EntityUid user)
    {
        if (hatch.Comp.Helicopter is not { } uid || !TryComp<BMHelicopterComponent>(uid, out var heli) || IsAirborne(heli))
            return;

        if (FindOutside((uid, heli), hatch.Comp.Side, 0.55f) is not { } target)
        {
            _popup.PopupEntity(Loc.GetString("bm-heli-exit-blocked"), user, user);
            return;
        }

        if (TryComp<BuckleComponent>(user, out var buckle) && buckle.Buckled && !_buckle.TryUnbuckle(user, user, true))
            return;

        StopPeek(user);
        OpenHatch(hatch, hatch.Comp);
        _audio.PlayPvs(heli.DoorSound, hatch);
        Teleport(user, target);
        _audio.PlayPvs(heli.DoorSound, uid);
        RefreshSubscriptions((uid, heli));
    }

    private MapCoordinates? FindLandingSpot(EntityUid uid, int radius)
    {
        var here = _transform.GetMapCoordinates(uid);
        var coords = Transform(uid).Coordinates;
        if (IsFree(coords))
            return null;

        for (var r = 1; r <= radius; r++)
        {
            for (var x = -r; x <= r; x++)
            {
                for (var y = -r; y <= r; y++)
                {
                    if (Math.Max(Math.Abs(x), Math.Abs(y)) != r)
                        continue;

                    var candidate = here.Offset(new Vector2(x, y));
                    var candidateCoords = _transform.ToCoordinates(candidate);
                    if (IsFree(candidateCoords))
                        return candidate;
                }
            }
        }

        return null;
    }

    protected override void Peek(Entity<BMHelicopterHatchComponent> hatch, EntityUid user)
    {
        if (hatch.Comp.Helicopter is not { } uid || !TryComp<BMHelicopterComponent>(uid, out var heli))
            return;

        if (HasComp<BMHelicopterPeekerComponent>(user))
        {
            StopPeek(user);
            return;
        }

        if (heli.Viewers.Contains(user))
            return;

        var peeker = EnsureComp<BMHelicopterPeekerComponent>(user);
        peeker.Helicopter = uid;
        peeker.Origin = _transform.GetWorldPosition(user);
        AddViewer((uid, heli), user);
        _popup.PopupEntity(Loc.GetString("bm-heli-peek-hint"), user, user);
    }

    private void StopPeek(EntityUid who)
    {
        if (!TryComp<BMHelicopterPeekerComponent>(who, out var peeker))
            return;

        RemComp<BMHelicopterPeekerComponent>(who);
        if (TryComp<BMHelicopterComponent>(peeker.Helicopter, out var heli))
        {
            if (heli.Pilot != who)
                RemoveViewer((peeker.Helicopter, heli), who);
            return;
        }

        _eye.SetTarget(who, null);
        _contentEye.ResetZoom(who);
        _eye.SetPvsScale(who, 1f);
    }

    private void UpdatePeekers()
    {
        var stop = new List<EntityUid>();
        var query = EntityQueryEnumerator<BMHelicopterPeekerComponent>();
        while (query.MoveNext(out var uid, out var peeker))
        {
            if (TerminatingOrDeleted(peeker.Helicopter)
                || (_transform.GetWorldPosition(uid) - peeker.Origin).LengthSquared() > 0.09f)
            {
                stop.Add(uid);
            }
        }

        foreach (var uid in stop)
        {
            StopPeek(uid);
        }
    }
}

[RegisterComponent]
public sealed partial class BMHelicopterFixtureComponent : Component
{
}

[RegisterComponent]
public sealed partial class BMHelicopterPeekerComponent : Component
{
    [ViewVariables]
    public EntityUid Helicopter;

    [ViewVariables]
    public Vector2 Origin;
}
