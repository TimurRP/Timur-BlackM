using System.Numerics;
using Content.Shared._BlackM.Environment;
using Content.Shared._BlackM.RiftHotspot;
using Content.Shared.Maps;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._BlackM.RiftHotspot;

public sealed partial class RiftPocketSystem
{
    private const string PocketParallax = "BlackMRiftVoid";
    private static readonly Color PocketLight = Color.FromHex("#56467E");

    private const int IsleCount = 5;
    private const int ArrivalIsle = 0;
    private const int CoreIsle = IsleCount - 1;
    private const int LayoutAttempts = 200;

    private const int GroveBiome = 0;
    private const int FleshBiome = 1;
    private const int CrystalBiome = 2;

    private const string RockTile = "FloorRiftRockBlackM";
    private const string MossTile = "FloorRiftMossBlackM";

    private static readonly EntProtoId CorePrototype = "RiftCoreBlackM";
    private static readonly EntProtoId BarrierPrototype = "RiftBarrierBlackM";
    private static readonly EntProtoId MotePrototype = "RiftMoteBlackM";
    private static readonly EntProtoId JumpPadPrototype = "RiftJumpPadBlackM";
    private static readonly EntProtoId CaveRockPrototype = "RiftCaveRockBlackM";
    private static readonly EntProtoId AbyssGlowPrototype = "RiftAbyssGlowBlackM";
    private static readonly EntProtoId ArrivalGlowPrototype = "RiftArrivalGlowBlackM";
    private static readonly EntProtoId GroveGlowPrototype = "RiftGlowVioletBlackM";
    private static readonly EntProtoId FillGlowPrototype = "RiftFillGlowBlackM";
    private const float FillGlowSpacing = 8f;
    private const int DebrisPerIsle = 7;
    private const int DebrisMinGap = 3;
    private const int DebrisMaxGap = 11;
    private const float DebrisSpacing = 4.5f;

    private static readonly EntProtoId[] DebrisRocks =
    {
        "RiftDebrisRockOneBlackM",
        "RiftDebrisRockTwoBlackM",
        "RiftDebrisRockThreeBlackM",
    };

    private static readonly EntProtoId[] DebrisCrystals =
    {
        "RiftDebrisShardOneBlackM",
        "RiftDebrisShardTwoBlackM",
        "RiftDebrisCrystalBlackM",
    };

    private static readonly string[] BiomeGlows =
    {
        "RiftGlowTealBlackM",
        "RiftGlowPinkBlackM",
        "RiftGlowVioletBlackM",
    };

    private static readonly string[] IsletGlows =
    {
        "RiftGlowTealBlackM",
        "RiftGlowVioletBlackM",
        "RiftGlowAmberBlackM",
    };

    private static readonly string[] ShadowTrees =
    {
        "RiftShadowTreeOneBlackM",
        "RiftShadowTreeTwoBlackM",
        "RiftShadowTreeThreeBlackM",
        "RiftShadowTreeFourBlackM",
        "RiftShadowTreeFiveBlackM",
        "RiftShadowTreeSixBlackM",
    };

    private sealed record PatchDef(
        float Weight,
        (string Id, float Weight)[] Solids,
        int SolidMin,
        int SolidMax,
        (string Id, float Weight)[] Props,
        float Density,
        (string Id, float Weight)[] Ground,
        float RadiusMin,
        float RadiusMax);

    private sealed record BiomeDef(
        PatchDef[] Patches,
        (string Id, float Weight)[] Grass,
        float GrassRate,
        float MossCut,
        (string Id, float Weight)[] Filler,
        (string Id, float Weight)[] Rim,
        (string Id, float Weight)[] Cave,
        int Groves,
        int PatchArea,
        int Caves);

    private static readonly BiomeDef[] Biomes =
    {
        new(
            new PatchDef[]
            {
                new(3f, new[] { ("RiftLightStalkBlackM", 1f) }, 2, 3,
                    new[] { ("RiftMushroomOneBlackM", 3f), ("RiftGrassOneBlackM", 2f) }, 0.17f,
                    new[] { ("RiftPuddleTealBlackM", 1f) }, 2.6f, 3.4f),
                new(3f, Array.Empty<(string, float)>(), 0, 0,
                    new[] { ("RiftMushroomOneBlackM", 2f), ("RiftMushroomThreeBlackM", 2f) }, 0.23f,
                    new[] { ("RiftFissureTealBlackM", 1f) }, 2.2f, 3f),
                new(2f, new[] { ("RiftCoralBlackM", 1f) }, 2, 4,
                    new[] { ("RiftAnemoneTealBlackM", 3f), ("RiftTendrilTwoBlackM", 1f) }, 0.17f,
                    new[] { ("RiftPuddleTealBlackM", 2f) }, 2.4f, 3.2f),
                new(1f, new[] { ("RiftBoulderThreeBlackM", 2f), ("RiftBoulderOneBlackM", 1f) }, 1, 2,
                    new[] { ("RiftTendrilTwoBlackM", 1f), ("RiftGrassThreeBlackM", 1f) }, 0.1f,
                    new[] { ("RiftPebblesBlackM", 1f) }, 1.8f, 2.4f),
            },
            new[] { ("RiftGrassOneBlackM", 2f), ("RiftGrassThreeBlackM", 2f) }, 0.12f, 0.5f,
            new[] { ("RiftPebblesBlackM", 2f), ("RiftMushroomOneBlackM", 1f), ("RiftAnemoneTealBlackM", 1f) },
            new[] { ("RiftBoulderThreeBlackM", 2f), ("RiftBoulderOneBlackM", 1f) },
            new[] { ("RiftMushroomThreeBlackM", 2f), ("RiftMushroomOneBlackM", 1f) },
            4,
            50,
            1),
        new(
            new PatchDef[]
            {
                new(3f, new[] { ("RiftTentacleBlackM", 1f) }, 1, 2,
                    new[] { ("RiftTendrilOneBlackM", 3f), ("RiftEggsBlackM", 2f) }, 0.18f,
                    new[] { ("RiftPuddleVioletBlackM", 1f) }, 2.4f, 3.2f),
                new(3f, new[] { ("RiftSpindlePodBlackM", 1f) }, 2, 3,
                    new[] { ("RiftBulbBlackM", 2f), ("RiftEggsBlackM", 1f) }, 0.14f,
                    new[] { ("RiftPuddleVioletBlackM", 1f) }, 2.4f, 3.2f),
                new(2f, new[] { ("RiftLampTreeBlackM", 1f) }, 2, 3,
                    new[] { ("RiftAnemonePinkBlackM", 2f), ("RiftGrassTwoBlackM", 3f) }, 0.17f,
                    Array.Empty<(string, float)>(), 2.6f, 3.4f),
                new(1f, Array.Empty<(string, float)>(), 0, 0,
                    new[] { ("RiftBonesBlackM", 2f), ("RiftTendrilOneBlackM", 1f) }, 0.12f,
                    new[] { ("RiftPebblesBlackM", 1f) }, 1.8f, 2.4f),
            },
            new[] { ("RiftGrassTwoBlackM", 1f) }, 0.08f, 0.56f,
            new[] { ("RiftPebblesBlackM", 2f), ("RiftBulbBlackM", 1f), ("RiftEggsBlackM", 1f) },
            new[] { ("RiftBoulderOneBlackM", 1f), ("RiftBoulderThreeBlackM", 1f) },
            new[] { ("RiftBonesBlackM", 2f), ("RiftEggsBlackM", 1f) },
            3,
            50,
            1),
        new(
            new PatchDef[]
            {
                new(3f, Array.Empty<(string, float)>(), 0, 0,
                    new[] { ("RiftVioletCrystalOneBlackM", 2f), ("RiftVioletCrystalTwoBlackM", 2f) }, 0.17f,
                    new[] { ("RiftFissureVioletBlackM", 2f) }, 2.4f, 3.2f),
                new(3f, Array.Empty<(string, float)>(), 0, 0,
                    new[] { ("RiftAmberClusterBlackM", 2f), ("RiftShardOneBlackM", 1f), ("RiftShardTwoBlackM", 1f) }, 0.17f,
                    new[] { ("RiftPebblesBlackM", 1f) }, 2.2f, 3f),
                new(2f, Array.Empty<(string, float)>(), 0, 0,
                    new[] { ("RiftVioletCrystalTwoBlackM", 2f), ("RiftMushroomTwoBlackM", 2f) }, 0.19f,
                    new[] { ("RiftFissureVioletBlackM", 1f) }, 2f, 2.8f),
                new(1f, new[] { ("RiftBoulderOneBlackM", 1f), ("RiftBoulderTwoBlackM", 1f) }, 1, 2,
                    new[] { ("RiftShardTwoBlackM", 1f) }, 0.08f,
                    new[] { ("RiftPebblesBlackM", 2f) }, 1.8f, 2.4f),
                new(2f, new[] { ("RiftLightStalkBlackM", 1f) }, 2, 3,
                    new[] { ("RiftVioletCrystalOneBlackM", 2f), ("RiftMushroomTwoBlackM", 2f), ("RiftGrassThreeBlackM", 1f) }, 0.18f,
                    new[] { ("RiftFissureVioletBlackM", 1f) }, 2.6f, 3.4f),
                new(2f, new[] { ("RiftLampTreeBlackM", 1f) }, 1, 2,
                    new[] { ("RiftAmberClusterBlackM", 1f), ("RiftGrassOneBlackM", 2f), ("RiftMushroomTwoBlackM", 1f) }, 0.16f,
                    new[] { ("RiftPuddleVioletBlackM", 1f) }, 2.4f, 3.2f),
            },
            new[] { ("RiftGrassOneBlackM", 2f), ("RiftGrassThreeBlackM", 1f) }, 0.1f, 0.52f,
            new[] { ("RiftPebblesBlackM", 2f), ("RiftShardTwoBlackM", 1f), ("RiftVioletCrystalTwoBlackM", 1f) },
            new[] { ("RiftBoulderOneBlackM", 1f), ("RiftBoulderTwoBlackM", 1f) },
            new[] { ("RiftVioletCrystalOneBlackM", 2f), ("RiftAmberClusterBlackM", 1f) },
            3,
            36,
            2),
    };

    private sealed class PocketLayout
    {
        public List<HashSet<Vector2i>> Isles = new();
        public Vector2i[] Centers = new Vector2i[IsleCount];
        public int[] Biomes = new int[IsleCount];
        public HashSet<Vector2i> Islands = new();
        public HashSet<Vector2i> Islets = new();
        public List<(Vector2i Center, float Radius)> IsletShapes = new();
        public HashSet<Vector2i> Land = new();
        public HashSet<Vector2i> Moss = new();
        public HashSet<Vector2i> Reserved = new();
        public HashSet<Vector2i> PadZone = new();
        public HashSet<Vector2i> Solids = new();
        public HashSet<Vector2i> Props = new();
        public HashSet<Vector2i> Caves = new();
        public HashSet<Vector2i> Trees = new();
        public List<(Vector2i Tile, BiomeDef Biome)> CaveCenters = new();
        public List<Vector2i> GroveCenters = new();
        public List<(Vector2i Tile, Vector2i Target, int Isle)> Pads = new();
        public List<(Vector2i Tile, int Isle)> Landings = new();

        public Vector2i Arrival => Centers[ArrivalIsle];
        public Vector2i Core => Centers[CoreIsle];
    }

    private EntityUid BuildPocket(Entity<RiftPocketLinkComponent> link, RiftHotspotComponent hotspot)
    {
        var map = _maps.CreateMap(out var mapId);
        var env = new NoSpaceComponent { MapLight = PocketLight, Parallax = PocketParallax };
        AddComp(map, env);
        _noSpace.Apply((map, env));

        var seed = _random.Next(1, int.MaxValue);
        var atmosphere = AddComp<RiftAtmosphereComponent>(map);
        atmosphere.Seed = seed;
        Dirty(map, atmosphere);

        var grid = _maps.CreateGridEntity(mapId);
        grid.Comp.CanSplit = false;
        var rng = new System.Random(seed);

        var layout = ShapeLayout(rng, seed);

        var tiles = new List<(Vector2i, Tile)>();
        foreach (var tile in layout.Land)
            tiles.Add((tile, PickTile(layout.Moss.Contains(tile) ? MossTile : RockTile)));

        _maps.SetTiles(grid.Owner, grid.Comp, tiles);

        var pocket = new RiftPocketComponent
        {
            Hotspot = link.Owner,
            Grid = grid.Owner,
            Arrival = Center(layout.Arrival),
            CorePosition = Center(layout.Core),
        };
        AddComp(map, pocket);

        var mood = AddComp<RiftPocketMoodComponent>(map);
        mood.Calm = PocketLight;
        mood.ShatterDuration = link.Comp.ReturnDelay;
        Dirty(map, mood);

        link.Comp.Map = map;
        link.Comp.Grid = grid.Owner;

        BuildEdges(grid, layout.Land);
        BuildLandmarks(grid, pocket, layout);
        Decorate(grid, layout, rng, seed);
        Illuminate(grid, layout, rng);
        ScatterDebris(grid, layout, rng);
        PopulateMobs(grid, pocket, link.Comp, layout, rng);

        return map;
    }

    private static PocketLayout ShapeLayout(System.Random rng, int seed)
    {
        var layout = new PocketLayout();
        var radii = new float[IsleCount];
        var points = new Vector2[IsleCount];

        var placed = false;
        for (var attempt = 0; attempt < LayoutAttempts && !placed; attempt++)
        {
            for (var i = 0; i < IsleCount; i++)
                radii[i] = i == CoreIsle ? NextFloat(rng, 12.5f, 14f) : NextFloat(rng, 10.5f, 13f);

            var heading = NextFloat(rng, 0f, MathF.Tau);
            var sign = rng.Next(2) == 0 ? -1f : 1f;
            points[0] = Vector2.Zero;
            for (var i = 1; i < IsleCount; i++)
            {
                if (i > 1)
                {
                    if (rng.NextDouble() < 0.4)
                        sign = -sign;

                    heading += sign * NextFloat(rng, 0.35f, 1.15f);
                }

                var dist = radii[i - 1] + radii[i] + NextFloat(rng, 5.5f, 7f);
                points[i] = points[i - 1] + new Vector2(MathF.Cos(heading), MathF.Sin(heading)) * dist;
            }

            placed = LayoutClear(points, radii);
        }

        if (!placed)
        {
            var heading = NextFloat(rng, 0f, MathF.Tau);
            var dir = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
            points[0] = Vector2.Zero;
            for (var i = 1; i < IsleCount; i++)
                points[i] = points[i - 1] + dir * (radii[i - 1] + radii[i] + 6f);
        }

        for (var i = 0; i < IsleCount; i++)
            layout.Centers[i] = Floor(points[i]);

        for (var i = 0; i < IsleCount; i++)
            layout.Isles.Add(ShapeIsland(layout.Centers, radii, i, rng, seed + i * 101));

        for (var i = 1; i < IsleCount; i++)
        {
            for (var j = 0; j < i; j++)
            {
                var other = layout.Isles[j];
                layout.Isles[i].RemoveWhere(tile => NearAny(other, tile, 3));
            }
        }

        for (var i = 0; i < IsleCount - 1; i++)
        {
            var from = layout.Centers[i];
            var to = layout.Centers[i + 1];
            var dir = Vector2.Normalize(new Vector2(to.X - from.X, to.Y - from.Y));
            var exitEdge = EdgePoint(layout.Isles[i], from, dir);
            var entryEdge = EdgePoint(layout.Isles[i + 1], to, -dir);
            var exit = Floor(exitEdge - dir * 2f);
            var entry = Floor(entryEdge + dir * 2f);
            var exitLanding = Floor(Center(exit) - dir * 3f);
            var entryLanding = Floor(Center(entry) + dir * 3f);
            layout.Pads.Add((exit, entryLanding, i));
            layout.Pads.Add((entry, exitLanding, i + 1));
            layout.Landings.Add((exitLanding, i));
            layout.Landings.Add((entryLanding, i + 1));
        }

        var paths = new List<(Vector2i From, Vector2i To)>();
        for (var i = 0; i < IsleCount; i++)
        {
            var points2 = new List<Vector2i>();
            if (i == ArrivalIsle || i == CoreIsle)
                points2.Add(layout.Centers[i]);

            foreach (var (tile, _, isle) in layout.Pads)
            {
                if (isle == i)
                    points2.Add(tile);
            }

            for (var k = 1; k < points2.Count; k++)
            {
                AddLine(layout.Isles[i], points2[0], points2[k], 1.2f);
                paths.Add((points2[0], points2[k]));
            }

            foreach (var (tile, _, isle) in layout.Pads)
            {
                if (isle == i)
                    AddDisc(layout.Isles[i], tile, 1.6f);
            }

            foreach (var (tile, isle) in layout.Landings)
            {
                if (isle == i)
                    AddDisc(layout.Isles[i], tile, 1.6f);
            }

            if (i == ArrivalIsle)
                AddDisc(layout.Isles[i], layout.Centers[i], 2.6f);
            else if (i == CoreIsle)
                AddDisc(layout.Isles[i], layout.Centers[i], 3.6f);

            layout.Isles[i] = Connected(layout.Isles[i], points2[0]);
        }

        foreach (var isle in layout.Isles)
            layout.Islands.UnionWith(isle);

        foreach (var (from, to) in paths)
            AddLine(layout.Reserved, from, to, 1.3f);

        AddDisc(layout.Reserved, layout.Arrival, 2.6f);
        AddDisc(layout.Reserved, layout.Core, 2.8f);
        foreach (var (tile, _, _) in layout.Pads)
            AddDisc(layout.PadZone, tile, 1.5f);
        foreach (var (tile, _) in layout.Landings)
            AddDisc(layout.PadZone, tile, 1.5f);

        layout.Reserved.UnionWith(layout.PadZone);
        layout.Reserved.IntersectWith(layout.Islands);

        ShapeIslets(layout, rng, seed);
        layout.Land.UnionWith(layout.Islands);
        layout.Land.UnionWith(layout.Islets);

        layout.Biomes[ArrivalIsle] = rng.Next(2) == 0 ? GroveBiome : FleshBiome;
        for (var i = 1; i < CoreIsle; i++)
            layout.Biomes[i] = layout.Biomes[i - 1] == GroveBiome ? FleshBiome : GroveBiome;
        layout.Biomes[CoreIsle] = CrystalBiome;

        ShapeMoss(layout, seed);
        return layout;
    }

    private static bool LayoutClear(Vector2[] points, float[] radii)
    {
        for (var i = 0; i < points.Length; i++)
        {
            for (var j = i + 2; j < points.Length; j++)
            {
                if (Vector2.Distance(points[i], points[j]) < radii[i] + radii[j] + 12f)
                    return false;
            }
        }

        return true;
    }

    private static HashSet<Vector2i> ShapeIsland(Vector2i[] centers, float[] radii, int index, System.Random rng, int seed)
    {
        var center = centers[index];
        var radius = radii[index];
        var a = radius;
        var b = radius * NextFloat(rng, 0.72f, 0.92f);
        var rotation = NextFloat(rng, 0f, MathF.PI);
        var cos = MathF.Cos(rotation);
        var sin = MathF.Sin(rotation);

        var avoid = new List<float>();
        if (index > 0)
            avoid.Add(Angle(center, centers[index - 1]));
        if (index < centers.Length - 1)
            avoid.Add(Angle(center, centers[index + 1]));

        var lobes = new List<(Vector2 Center, float Radius)>();
        var lobeCount = rng.Next(1, 3);
        for (var k = 0; k < lobeCount; k++)
        {
            var angle = 0f;
            for (var attempt = 0; attempt < 20; attempt++)
            {
                angle = NextFloat(rng, 0f, MathF.Tau);
                if (AngleClear(angle, avoid, 0.87f))
                    break;
            }

            var dist = radius * NextFloat(rng, 0.55f, 0.75f);
            var lobeRadius = radius * NextFloat(rng, 0.42f, 0.58f);
            lobes.Add((new Vector2(center.X + MathF.Cos(angle) * dist, center.Y + MathF.Sin(angle) * dist), lobeRadius));
        }

        var raw = new HashSet<Vector2i>();
        var ext = (int) (radius * 1.6f) + 3;
        for (var x = center.X - ext; x <= center.X + ext; x++)
        {
            for (var y = center.Y - ext; y <= center.Y + ext; y++)
            {
                float dx = x - center.X;
                float dy = y - center.Y;
                var u = dx * cos + dy * sin;
                var v = -dx * sin + dy * cos;
                var d = u / a * (u / a) + v / b * (v / b);
                foreach (var (lobe, lobeRadius) in lobes)
                {
                    var lx = x - lobe.X;
                    var ly = y - lobe.Y;
                    d = MathF.Min(d, (lx * lx + ly * ly) / (lobeRadius * lobeRadius));
                }

                var noise = Noise(x * 0.16f, y * 0.16f, seed) - 0.5f;
                var detail = Noise(x * 0.4f, y * 0.4f, seed + 7) - 0.5f;
                if (d + noise * 1.1f + detail * 0.35f < 1f)
                    raw.Add(new Vector2i(x, y));
            }
        }

        return raw;
    }

    private static HashSet<Vector2i> Connected(HashSet<Vector2i> raw, Vector2i start)
    {
        var connected = new HashSet<Vector2i> { start };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out var current))
        {
            foreach (var dir in Cardinals)
            {
                var next = current + dir;
                if (raw.Contains(next) && connected.Add(next))
                    queue.Enqueue(next);
            }
        }

        return connected;
    }

    private static Vector2 EdgePoint(HashSet<Vector2i> isle, Vector2i center, Vector2 dir)
    {
        var start = Center(center);
        var last = start;
        for (var t = 0f; t < 60f; t += 0.5f)
        {
            var point = start + dir * t;
            if (isle.Contains(Floor(point)))
                last = point;
            else if (t > 3f)
                break;
        }

        return last;
    }

    private static readonly Vector2i[] Cardinals =
    {
        new(1, 0), new(-1, 0), new(0, 1), new(0, -1),
    };

    private static void AddDisc(HashSet<Vector2i> set, Vector2i center, float radius)
    {
        var r = (int) MathF.Ceiling(radius);
        for (var dx = -r; dx <= r; dx++)
        {
            for (var dy = -r; dy <= r; dy++)
            {
                if (dx * dx + dy * dy <= radius * radius)
                    set.Add(center + new Vector2i(dx, dy));
            }
        }
    }

    private static void AddLine(HashSet<Vector2i> set, Vector2i from, Vector2i to, float radius)
    {
        var steps = Math.Max(1, (int) (Distance(from, to) * 2f));
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (float) steps;
            var point = new Vector2i(
                (int) MathF.Round(from.X + (to.X - from.X) * t),
                (int) MathF.Round(from.Y + (to.Y - from.Y) * t));
            AddDisc(set, point, radius);
        }
    }

    private static void ShapeIslets(PocketLayout layout, System.Random rng, int seed)
    {
        var minX = int.MaxValue;
        var maxX = int.MinValue;
        var minY = int.MaxValue;
        var maxY = int.MinValue;
        foreach (var tile in layout.Islands)
        {
            minX = Math.Min(minX, tile.X);
            maxX = Math.Max(maxX, tile.X);
            minY = Math.Min(minY, tile.Y);
            maxY = Math.Max(maxY, tile.Y);
        }

        var jumps = new List<(Vector2i From, Vector2i To)>();
        for (var i = 0; i + 1 < layout.Pads.Count; i += 2)
            jumps.Add((layout.Pads[i].Tile, layout.Pads[i + 1].Tile));

        for (var attempt = 0; attempt < 300 && layout.IsletShapes.Count < IsleCount * 3; attempt++)
        {
            var center = new Vector2i(rng.Next(minX - 9, maxX + 10), rng.Next(minY - 9, maxY + 10));
            var radius = NextFloat(rng, 1.4f, 3f);
            if (NearAny(layout.Islands, center, (int) radius + 5))
                continue;

            var clear = true;
            foreach (var (from, to) in jumps)
            {
                if (SegmentDistance(center, from, to) < radius + 3f)
                {
                    clear = false;
                    break;
                }
            }

            foreach (var (other, otherRadius) in layout.IsletShapes)
            {
                if (Distance(center, other) < radius + otherRadius + 4f)
                {
                    clear = false;
                    break;
                }
            }

            if (!clear)
                continue;

            var shape = new HashSet<Vector2i>();
            for (var dx = -4; dx <= 4; dx++)
            {
                for (var dy = -4; dy <= 4; dy++)
                {
                    var tile = center + new Vector2i(dx, dy);
                    var size = radius + (Noise(tile.X * 0.5f, tile.Y * 0.5f, seed + 17) - 0.5f) * 1.2f;
                    if (dx * dx + dy * dy <= size * size)
                        shape.Add(tile);
                }
            }

            if (shape.Count < 3)
                continue;

            layout.IsletShapes.Add((center, radius));
            layout.Islets.UnionWith(shape);
        }
    }

    private static void ShapeMoss(PocketLayout layout, int seed)
    {
        var owner = new Dictionary<Vector2i, int>();
        for (var i = 0; i < layout.Isles.Count; i++)
        {
            foreach (var tile in layout.Isles[i])
                owner[tile] = i;
        }

        foreach (var tile in layout.Land)
        {
            if (!Surrounded(layout.Land, tile, 1))
                continue;

            var biome = owner.TryGetValue(tile, out var isle) ? layout.Biomes[isle] : GroveBiome;
            if (Noise(tile.X * 0.2f, tile.Y * 0.2f, seed + 9) > Biomes[biome].MossCut)
                layout.Moss.Add(tile);
        }
    }

    private static bool Surrounded(HashSet<Vector2i> set, Vector2i tile, int range)
    {
        for (var dx = -range; dx <= range; dx++)
        {
            for (var dy = -range; dy <= range; dy++)
            {
                if (!set.Contains(tile + new Vector2i(dx, dy)))
                    return false;
            }
        }

        return true;
    }

    private static bool NearAny(HashSet<Vector2i> set, Vector2i tile, int range)
    {
        for (var dx = -range; dx <= range; dx++)
        {
            for (var dy = -range; dy <= range; dy++)
            {
                if (set.Contains(tile + new Vector2i(dx, dy)))
                    return true;
            }
        }

        return false;
    }

    private Tile PickTile(string id)
    {
        var def = (ContentTileDefinition) _tileDefs[id];
        return new Tile(def.TileId, variant: _tiles.PickVariant(def));
    }

    private void BuildEdges(Entity<MapGridComponent> grid, HashSet<Vector2i> land)
    {
        var walls = new HashSet<Vector2i>();
        foreach (var tile in land)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    var next = tile + new Vector2i(dx, dy);
                    if (!land.Contains(next))
                        walls.Add(next);
                }
            }
        }

        foreach (var wall in walls)
            Spawn(BarrierPrototype, Local(grid, wall));
    }

    private void BuildLandmarks(Entity<MapGridComponent> grid, RiftPocketComponent pocket, PocketLayout layout)
    {
        pocket.Core = Spawn(CorePrototype, Local(grid, layout.Core));

        foreach (var (tile, target, _) in layout.Pads)
            SpawnPad(grid, tile, target);
    }

    private void SpawnPad(EntityUid grid, Vector2i tile, Vector2i target)
    {
        var pad = Spawn(JumpPadPrototype, Local(grid, tile));
        if (!TryComp<RiftJumpPadComponent>(pad, out var comp))
            return;

        comp.Target = Center(target);
        comp.Grid = grid;
    }

    private void PlaceSolid(EntityUid grid, PocketLayout layout, Vector2i tile, string id)
    {
        Spawn(id, Local(grid, tile));
        layout.Solids.Add(tile);
    }

    private void PlaceProp(EntityUid grid, PocketLayout layout, Vector2i tile, string id, System.Random rng)
    {
        Spawn(id, Jitter(grid, tile, rng));
        layout.Props.Add(tile);
    }

    private static bool Occupied(PocketLayout layout, Vector2i tile)
    {
        return layout.Solids.Contains(tile) || layout.Props.Contains(tile);
    }

    private static string Pick((string Id, float Weight)[] table, System.Random rng)
    {
        var total = 0f;
        foreach (var (_, weight) in table)
            total += weight;

        var roll = (float) rng.NextDouble() * total;
        foreach (var (id, weight) in table)
        {
            roll -= weight;
            if (roll <= 0f)
                return id;
        }

        return table[^1].Id;
    }

    private static PatchDef PickPatch(PatchDef[] patches, List<PatchDef> nearby, System.Random rng)
    {
        var total = 0f;
        foreach (var patch in patches)
            total += patch.Weight * (nearby.Contains(patch) ? 0.15f : 1f);

        var roll = (float) rng.NextDouble() * total;
        foreach (var patch in patches)
        {
            roll -= patch.Weight * (nearby.Contains(patch) ? 0.15f : 1f);
            if (roll <= 0f)
                return patch;
        }

        return patches[^1];
    }

    private static PatchDef PickPatch(PatchDef[] patches, System.Random rng)
    {
        return PickPatch(patches, new List<PatchDef>(), rng);
    }

    private bool CanPlaceSolid(PocketLayout layout, HashSet<Vector2i> isle, Vector2i tile)
    {
        return isle.Contains(tile) &&
               !layout.Reserved.Contains(tile) &&
               !Occupied(layout, tile) &&
               !layout.Caves.Contains(tile) &&
               !NearAny(layout.Solids, tile, 1) &&
               !NearAny(layout.Trees, tile, 1) &&
               Distance(tile, layout.Core) > 3.2f;
    }

    private static void Shuffle<T>(List<T> list, System.Random rng)
    {
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    private static List<Vector2i> Sorted(IEnumerable<Vector2i> tiles)
    {
        var list = new List<Vector2i>(tiles);
        list.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
        return list;
    }

    private void Decorate(Entity<MapGridComponent> grid, PocketLayout layout, System.Random rng, int seed)
    {
        for (var i = 0; i < layout.Isles.Count; i++)
            DecorateIsle(grid, layout, layout.Isles[i], Biomes[layout.Biomes[i]], rng, seed);

        DecorateIslets(grid, layout, rng);

        var minX = float.MaxValue;
        var maxX = float.MinValue;
        var minY = float.MaxValue;
        var maxY = float.MinValue;
        foreach (var tile in layout.Land)
        {
            minX = MathF.Min(minX, tile.X);
            maxX = MathF.Max(maxX, tile.X);
            minY = MathF.Min(minY, tile.Y);
            maxY = MathF.Max(maxY, tile.Y);
        }

        for (var i = 0; i < 32; i++)
        {
            var pos = new Vector2(NextFloat(rng, minX - 4f, maxX + 4f), NextFloat(rng, minY - 4f, maxY + 4f));
            Spawn(MotePrototype, new EntityCoordinates(grid, pos));
        }
    }

    private void DecorateIsle(Entity<MapGridComponent> grid, PocketLayout layout, HashSet<Vector2i> isle, BiomeDef biome, System.Random rng, int seed)
    {
        var tiles = Sorted(isle);
        BuildCaves(grid, layout, isle, tiles, biome, rng, seed);
        PlantGroves(grid, layout, isle, tiles, biome, rng);

        var candidates = new List<Vector2i>();
        foreach (var tile in tiles)
        {
            if (!layout.Reserved.Contains(tile) &&
                !NearAny(layout.Reserved, tile, 1) &&
                !NearAny(layout.Caves, tile, 1) &&
                !Occupied(layout, tile))
                candidates.Add(tile);
        }

        Shuffle(candidates, rng);

        var centers = new List<(Vector2i Tile, PatchDef Patch)>();
        var target = Math.Max(3, candidates.Count / Math.Max(1, biome.PatchArea));
        var nearby = new List<PatchDef>();
        foreach (var tile in candidates)
        {
            if (centers.Count >= target)
                break;

            var free = true;
            nearby.Clear();
            foreach (var (other, patch) in centers)
            {
                var distance = Distance(tile, other);
                if (distance < 5f)
                {
                    free = false;
                    break;
                }

                if (distance < 10f)
                    nearby.Add(patch);
            }

            if (!free)
                continue;

            centers.Add((tile, PickPatch(biome.Patches, nearby, rng)));
        }

        foreach (var (center, patch) in centers)
        {
            var radius = NextFloat(rng, patch.RadiusMin, patch.RadiusMax);
            var area = new List<(Vector2i Tile, float Order)>();
            foreach (var tile in tiles)
            {
                var distance = Distance(tile, center);
                if (distance <= radius)
                    area.Add((tile, distance + (float) rng.NextDouble() * 1.2f));
            }

            area.Sort((a, b) => a.Order.CompareTo(b.Order));

            var solids = patch.Solids.Length > 0 ? rng.Next(patch.SolidMin, patch.SolidMax + 1) : 0;
            foreach (var (tile, _) in area)
            {
                if (solids <= 0)
                    break;

                if (Distance(tile, center) > radius * 0.75f || !CanPlaceSolid(layout, isle, tile))
                    continue;

                PlaceSolid(grid, layout, tile, Pick(patch.Solids, rng));
                solids--;
            }

            foreach (var (tile, _) in area)
            {
                if (Occupied(layout, tile) || layout.PadZone.Contains(tile) || layout.Caves.Contains(tile))
                    continue;

                var falloff = 1f - Distance(tile, center) / radius;
                if (layout.Reserved.Contains(tile))
                {
                    if (patch.Ground.Length > 0 && rng.NextDouble() < 0.04 * falloff)
                        PlaceProp(grid, layout, tile, Pick(patch.Ground, rng), rng);

                    continue;
                }

                if (rng.NextDouble() < patch.Density * (0.35f + 0.65f * falloff))
                    PlaceProp(grid, layout, tile, Pick(patch.Props, rng), rng);
                else if (patch.Ground.Length > 0 && rng.NextDouble() < 0.05)
                    PlaceProp(grid, layout, tile, Pick(patch.Ground, rng), rng);
            }
        }

        foreach (var tile in tiles)
        {
            if (layout.Reserved.Contains(tile) || Occupied(layout, tile) || Surrounded(layout.Land, tile, 1))
                continue;

            if (rng.NextDouble() < 0.03 && CanPlaceSolid(layout, isle, tile))
                PlaceSolid(grid, layout, tile, Pick(biome.Rim, rng));
        }

        foreach (var tile in tiles)
        {
            if (Occupied(layout, tile) || layout.PadZone.Contains(tile) || layout.Caves.Contains(tile))
                continue;

            if (layout.Moss.Contains(tile))
            {
                if (rng.NextDouble() < biome.GrassRate * (0.5f + Noise(tile.X * 0.3f, tile.Y * 0.3f, seed + 77)))
                    PlaceProp(grid, layout, tile, Pick(biome.Grass, rng), rng);
            }
            else if (!layout.Reserved.Contains(tile) && rng.NextDouble() < 0.012 && !NearAny(layout.Props, tile, 1))
            {
                PlaceProp(grid, layout, tile, Pick(biome.Filler, rng), rng);
            }
        }
    }

    private void DecorateIslets(Entity<MapGridComponent> grid, PocketLayout layout, System.Random rng)
    {
        foreach (var (center, radius) in layout.IsletShapes)
        {
            if (rng.NextDouble() < 0.4)
                continue;

            var patch = PickPatch(Biomes[rng.Next(Biomes.Length)].Patches, rng);
            var tiles = new List<Vector2i>();
            foreach (var tile in Sorted(layout.Islets))
            {
                if (Distance(tile, center) <= radius + 1.5f)
                    tiles.Add(tile);
            }

            if (tiles.Count == 0)
                continue;

            tiles.Sort((a, b) => Distance(a, center).CompareTo(Distance(b, center)));
            if (patch.Solids.Length > 0 && tiles.Count >= 7)
                PlaceSolid(grid, layout, tiles[0], Pick(patch.Solids, rng));

            for (var i = 1; i < tiles.Count; i++)
            {
                if (!Occupied(layout, tiles[i]) && rng.NextDouble() < patch.Density)
                    PlaceProp(grid, layout, tiles[i], Pick(patch.Props, rng), rng);
            }
        }
    }

    private void BuildCaves(Entity<MapGridComponent> grid, PocketLayout layout, HashSet<Vector2i> isle, List<Vector2i> tiles, BiomeDef biome, System.Random rng, int seed)
    {
        var count = isle.Count > 420 ? Math.Max(2, biome.Caves) : biome.Caves;
        var sites = new List<Vector2i>(tiles);
        Shuffle(sites, rng);

        var built = new List<(Vector2i Center, float Radius)>();
        foreach (var center in sites)
        {
            if (built.Count >= count)
                break;

            var radius = NextFloat(rng, 2.6f, 3.4f);
            if (Distance(center, layout.Core) < radius + 5f || !CaveFits(layout, isle, built, center, radius))
                continue;

            built.Add((center, radius));
            layout.CaveCenters.Add((center, biome));
            var opening = NextFloat(rng, 0f, MathF.Tau);
            var width = NextFloat(rng, 0.45f, 0.65f);
            var reach = (int) MathF.Ceiling(radius + 1.7f);
            var inside = new List<Vector2i>();

            for (var dx = -reach; dx <= reach; dx++)
            {
                for (var dy = -reach; dy <= reach; dy++)
                {
                    var tile = center + new Vector2i(dx, dy);
                    var distance = MathF.Sqrt(dx * dx + dy * dy);
                    var rough = (Noise(tile.X * 0.7f, tile.Y * 0.7f, seed + 41) - 0.5f) * 0.9f;
                    var outer = radius + 0.4f + rough;
                    if (distance > outer + 0.8f || !isle.Contains(tile) || layout.Reserved.Contains(tile))
                        continue;

                    layout.Caves.Add(tile);
                    if (distance < radius - 0.9f)
                    {
                        inside.Add(tile);
                        continue;
                    }

                    var angle = MathF.Atan2(dy, dx);
                    var gap = MathF.Abs((angle - opening + MathF.PI * 3f) % MathF.Tau - MathF.PI) < width;
                    if (gap || distance > outer && Hash(tile.X, tile.Y, seed + 43) < 0.6f)
                        continue;

                    Spawn(CaveRockPrototype, Local(grid, tile));
                    layout.Solids.Add(tile);
                }
            }

            var props = Math.Min(inside.Count, rng.Next(1, 3));
            for (var i = 0; i < props; i++)
            {
                var tile = inside[rng.Next(inside.Count)];
                if (!Occupied(layout, tile))
                    PlaceProp(grid, layout, tile, Pick(biome.Cave, rng), rng);
            }
        }
    }

    private static bool CaveFits(PocketLayout layout, HashSet<Vector2i> isle, List<(Vector2i Center, float Radius)> built, Vector2i center, float radius)
    {
        foreach (var (other, otherRadius) in built)
        {
            if (Distance(center, other) < radius + otherRadius + 5f)
                return false;
        }

        var reach = radius + 1.5f;
        var range = (int) MathF.Ceiling(reach);
        for (var dx = -range; dx <= range; dx++)
        {
            for (var dy = -range; dy <= range; dy++)
            {
                if (dx * dx + dy * dy > reach * reach)
                    continue;

                var tile = center + new Vector2i(dx, dy);
                if (!isle.Contains(tile) || layout.Reserved.Contains(tile) || Occupied(layout, tile))
                    return false;
            }
        }

        return true;
    }

    private void PlantGroves(Entity<MapGridComponent> grid, PocketLayout layout, HashSet<Vector2i> isle, List<Vector2i> tiles, BiomeDef biome, System.Random rng)
    {
        var sites = new List<Vector2i>();
        foreach (var tile in tiles)
        {
            if (CanPlantTree(layout, isle, tile) && Distance(tile, layout.Core) > 7f)
                sites.Add(tile);
        }

        Shuffle(sites, rng);

        var groves = new List<Vector2i>();
        var target = biome.Groves + rng.Next(2);
        foreach (var center in sites)
        {
            if (groves.Count >= target)
                break;

            var free = true;
            foreach (var other in groves)
            {
                if (Distance(center, other) < 8f)
                {
                    free = false;
                    break;
                }
            }

            if (!free)
                continue;

            groves.Add(center);
            layout.GroveCenters.Add(center);
            var radius = NextFloat(rng, 2.6f, 3.8f);
            var trees = rng.Next(5, 10);
            var area = new List<(Vector2i Tile, float Order)>();
            foreach (var tile in tiles)
            {
                var distance = Distance(tile, center);
                if (distance <= radius)
                    area.Add((tile, distance + (float) rng.NextDouble() * 1.8f));
            }

            area.Sort((a, b) => a.Order.CompareTo(b.Order));
            foreach (var (tile, _) in area)
            {
                if (trees <= 0)
                    break;

                if (!CanPlantTree(layout, isle, tile))
                    continue;

                PlantTree(grid, layout, tile, rng);
                trees--;
            }
        }

        foreach (var tile in tiles)
        {
            if (Surrounded(layout.Land, tile, 1) || NearAny(layout.Trees, tile, 2))
                continue;

            if (rng.NextDouble() < 0.06 && CanPlantTree(layout, isle, tile))
                PlantTree(grid, layout, tile, rng);
        }
    }

    private static bool CanPlantTree(PocketLayout layout, HashSet<Vector2i> isle, Vector2i tile)
    {
        if (!isle.Contains(tile) ||
            layout.Reserved.Contains(tile) ||
            layout.Caves.Contains(tile) ||
            Occupied(layout, tile) ||
            NearAny(layout.PadZone, tile, 1) ||
            NearAny(layout.Solids, tile, 1) ||
            Distance(tile, layout.Core) <= 4f)
            return false;

        foreach (var dir in Cardinals)
        {
            if (layout.Trees.Contains(tile + dir))
                return false;
        }

        return true;
    }

    private void PlantTree(EntityUid grid, PocketLayout layout, Vector2i tile, System.Random rng)
    {
        Spawn(ShadowTrees[rng.Next(ShadowTrees.Length)], Jitter(grid, tile, rng));
        layout.Trees.Add(tile);
        layout.Props.Add(tile);
    }

    private void Illuminate(Entity<MapGridComponent> grid, PocketLayout layout, System.Random rng)
    {
        Spawn(ArrivalGlowPrototype, Local(grid, layout.Arrival));

        var fill = new List<Vector2i>();
        foreach (var tile in Sorted(layout.Land))
        {
            if (layout.Solids.Contains(tile))
                continue;

            var free = true;
            foreach (var other in fill)
            {
                if (Distance(tile, other) < FillGlowSpacing)
                {
                    free = false;
                    break;
                }
            }

            if (!free)
                continue;

            fill.Add(tile);
            Spawn(FillGlowPrototype, Local(grid, tile));
        }

        foreach (var (tile, biome) in layout.CaveCenters)
            Spawn(BiomeGlows[Array.IndexOf(Biomes, biome)], Local(grid, tile));

        foreach (var tile in layout.GroveCenters)
        {
            if (rng.NextDouble() < 0.9)
                Spawn(GroveGlowPrototype, Local(grid, tile));
        }

        foreach (var (center, _) in layout.IsletShapes)
        {
            if (rng.NextDouble() < 0.75)
                Spawn(IsletGlows[rng.Next(IsletGlows.Length)], Local(grid, center));
        }

        var rim = new List<Vector2i>();
        foreach (var tile in layout.Islands)
        {
            for (var dx = -2; dx <= 2; dx++)
            {
                for (var dy = -2; dy <= 2; dy++)
                {
                    var next = tile + new Vector2i(dx, dy);
                    if (!layout.Land.Contains(next) && !NearAny(layout.Land, next, 1))
                        rim.Add(next);
                }
            }
        }

        rim = Sorted(new HashSet<Vector2i>(rim));
        Shuffle(rim, rng);

        var placed = new List<Vector2i>();
        var target = IsleCount * 5;
        foreach (var tile in rim)
        {
            if (placed.Count >= target)
                break;

            var free = true;
            foreach (var other in placed)
            {
                if (Distance(tile, other) < 8f)
                {
                    free = false;
                    break;
                }
            }

            if (!free)
                continue;

            placed.Add(tile);
            Spawn(AbyssGlowPrototype, Local(grid, tile));
        }
    }

    private void ScatterDebris(Entity<MapGridComponent> grid, PocketLayout layout, System.Random rng)
    {
        var minX = int.MaxValue;
        var maxX = int.MinValue;
        var minY = int.MaxValue;
        var maxY = int.MinValue;
        foreach (var tile in layout.Land)
        {
            minX = Math.Min(minX, tile.X);
            maxX = Math.Max(maxX, tile.X);
            minY = Math.Min(minY, tile.Y);
            maxY = Math.Max(maxY, tile.Y);
        }

        var target = IsleCount * DebrisPerIsle;
        var placed = new List<Vector2i>();
        for (var attempt = 0; attempt < target * 40 && placed.Count < target; attempt++)
        {
            var tile = new Vector2i(
                rng.Next(minX - DebrisMaxGap, maxX + DebrisMaxGap + 1),
                rng.Next(minY - DebrisMaxGap, maxY + DebrisMaxGap + 1));

            if (NearAny(layout.Land, tile, DebrisMinGap) || !NearAny(layout.Land, tile, DebrisMaxGap))
                continue;

            var free = true;
            foreach (var other in placed)
            {
                if (Distance(tile, other) < DebrisSpacing)
                {
                    free = false;
                    break;
                }
            }

            if (!free)
                continue;

            placed.Add(tile);
            var crystal = rng.NextDouble() < 0.35;
            var pool = crystal ? DebrisCrystals : DebrisRocks;
            var uid = Spawn(pool[rng.Next(pool.Length)], Jitter(grid, tile, rng));
            if (!TryComp<RiftDebrisComponent>(uid, out var debris))
                continue;

            debris.Depth = crystal ? NextFloat(rng, 0.92f, 1f) : NextFloat(rng, 0.84f, 1f);
            debris.Drift = NextFloat(rng, 0.2f, 0.45f);
            debris.Period = NextFloat(rng, 7f, 13f);
            debris.Spin = NextFloat(rng, 3f, 11f) * (rng.Next(2) == 0 ? -1f : 1f);
            debris.Phase = NextFloat(rng, 0f, MathF.Tau);
            Dirty(uid, debris);
        }
    }

    private void PopulateMobs(Entity<MapGridComponent> grid, RiftPocketComponent pocket, RiftPocketLinkComponent link, PocketLayout layout, System.Random rng)
    {
        for (var i = 0; i < layout.Isles.Count; i++)
        {
            var spots = new List<Vector2>();
            foreach (var tile in layout.Isles[i])
            {
                if (layout.Reserved.Contains(tile) ||
                    layout.Solids.Contains(tile) ||
                    i == ArrivalIsle && Distance(tile, layout.Arrival) < 8f ||
                    i == CoreIsle && Distance(tile, layout.Core) < 2.5f)
                    continue;

                spots.Add(Center(tile));
            }

            pocket.IslandCenters.Add(Center(layout.Centers[i]));
            pocket.IslandSpots.Add(spots);

            var count = i == ArrivalIsle ? link.InitialMobs : i == CoreIsle ? link.CoreGuards : link.MiddleMobs;
            SpawnInitial(grid, pocket, link, spots, count, rng);
        }
    }

    private static List<Vector2>? NearestIslandSpots(RiftPocketComponent pocket, Vector2 position)
    {
        List<Vector2>? best = null;
        var bestDistance = float.MaxValue;
        for (var i = 0; i < pocket.IslandCenters.Count && i < pocket.IslandSpots.Count; i++)
        {
            var distance = Vector2.DistanceSquared(pocket.IslandCenters[i], position);
            if (distance >= bestDistance)
                continue;

            bestDistance = distance;
            best = pocket.IslandSpots[i];
        }

        return best;
    }

    private void SpawnInitial(EntityUid grid, RiftPocketComponent pocket, RiftPocketLinkComponent link, List<Vector2> spots, int count, System.Random rng)
    {
        if (spots.Count == 0 || link.Mobs.Count == 0)
            return;

        for (var i = 0; i < count; i++)
            pocket.Alive.Add(_hotspot.SpawnMob(link.Mobs, new EntityCoordinates(grid, spots[rng.Next(spots.Count)])));
    }

    private static Vector2 Center(Vector2i tile)
    {
        return new Vector2(tile.X + 0.5f, tile.Y + 0.5f);
    }

    private static EntityCoordinates Local(EntityUid grid, Vector2i tile)
    {
        return new EntityCoordinates(grid, Center(tile));
    }

    private static EntityCoordinates Jitter(EntityUid grid, Vector2i tile, System.Random rng)
    {
        var offset = new Vector2((float) rng.NextDouble() - 0.5f, (float) rng.NextDouble() - 0.5f) * 0.5f;
        return new EntityCoordinates(grid, Center(tile) + offset);
    }

    private static Vector2i Floor(Vector2 point)
    {
        return new Vector2i((int) MathF.Floor(point.X), (int) MathF.Floor(point.Y));
    }

    private static float NextFloat(System.Random rng, float min, float max)
    {
        return min + (float) rng.NextDouble() * (max - min);
    }

    private static float Angle(Vector2i from, Vector2i to)
    {
        return MathF.Atan2(to.Y - from.Y, to.X - from.X);
    }

    private static bool AngleClear(float angle, List<float> avoid, float margin)
    {
        foreach (var other in avoid)
        {
            var delta = MathF.Abs((angle - other + MathF.PI * 3f) % MathF.Tau - MathF.PI);
            if (delta < margin)
                return false;
        }

        return true;
    }

    private static float SegmentDistance(Vector2i point, Vector2i from, Vector2i to)
    {
        var a = new Vector2(from.X, from.Y);
        var ab = new Vector2(to.X - from.X, to.Y - from.Y);
        var ap = new Vector2(point.X, point.Y) - a;
        var length = ab.LengthSquared();
        var t = length > 0f ? Math.Clamp(Vector2.Dot(ap, ab) / length, 0f, 1f) : 0f;
        return (ap - ab * t).Length();
    }

    private static float Distance(Vector2i a, Vector2i b)
    {
        return new Vector2(a.X - b.X, a.Y - b.Y).Length();
    }

    private static float Noise(float x, float y, int seed)
    {
        var total = 0f;
        var amplitude = 1f;
        var norm = 0f;
        var frequency = 1f;
        for (var i = 0; i < 3; i++)
        {
            total += ValueNoise(x * frequency, y * frequency, seed + i * 31) * amplitude;
            norm += amplitude;
            amplitude *= 0.5f;
            frequency *= 2f;
        }

        return total / norm;
    }

    private static float ValueNoise(float x, float y, int seed)
    {
        var xi = (int) MathF.Floor(x);
        var yi = (int) MathF.Floor(y);
        var xf = x - xi;
        var yf = y - yi;
        var u = xf * xf * (3f - 2f * xf);
        var v = yf * yf * (3f - 2f * yf);
        var a = Hash(xi, yi, seed);
        var b = Hash(xi + 1, yi, seed);
        var c = Hash(xi, yi + 1, seed);
        var d = Hash(xi + 1, yi + 1, seed);
        return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
    }

    private static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            var n = (uint) (x * 374761393 + y * 668265263 + seed * 144269504);
            n = (n ^ (n >> 13)) * 1274126177u;
            return ((n ^ (n >> 16)) & 0xFFFF) / 65535f;
        }
    }
}
