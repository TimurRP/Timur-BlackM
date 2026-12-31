using System.Numerics;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._BlackM.RiftHotspot;

[RegisterComponent, Access(typeof(RiftHotspotRuleSystem))]
public sealed partial class RiftHotspotRuleComponent : Component
{
    [DataField]
    public EntProtoId Prototype = "RiftHotspotBlackM";

    [ViewVariables]
    public EntityUid? Spawned;
}

[RegisterComponent, Access(typeof(RiftHotspotSystem))]
public sealed partial class RiftHotspotSpawnerComponent : Component
{
    [DataField]
    public Dictionary<EntProtoId, float> Mobs = new()
    {
        { "MobHeadcrabStationBlackM", 5f },
        { "MobHoundeyeStationBlackM", 3f },
        { "MobVortigauntStationBlackM", 1.5f },
    };

    [DataField]
    public TimeSpan FirstSpawnDelay = TimeSpan.FromSeconds(40);

    [DataField]
    public TimeSpan MinSpawnInterval = TimeSpan.FromSeconds(50);

    [DataField]
    public TimeSpan MaxSpawnInterval = TimeSpan.FromSeconds(80);

    [DataField]
    public int MinBatch = 1;

    [DataField]
    public int MaxBatch = 1;

    [DataField]
    public int SpawnBudget = 10;

    [DataField]
    public int MaxAlive = 3;

    [DataField]
    public int SpawnRadius = 3;

    [DataField]
    public SoundSpecifier? SpawnSound = new SoundPathSpecifier("/Audio/_BlackM/Effects/RiftHotspot/portal_spawn.ogg");

    [DataField]
    public SoundSpecifier? OpenSound = new SoundPathSpecifier("/Audio/_BlackM/Effects/RiftHotspot/portal_open.ogg");

    [DataField]
    public SoundSpecifier? CollapseSound = new SoundPathSpecifier("/Audio/_BlackM/Effects/RiftHotspot/portal_close.ogg");

    [ViewVariables]
    public EntityUid? Rule;

    [ViewVariables]
    public TimeSpan NextSpawn;

    [ViewVariables]
    public int Spawned;

    [ViewVariables]
    public HashSet<EntityUid> Alive = new();
}

[ByRefEvent]
public readonly record struct RiftHotspotCollapsedEvent(EntityUid Hotspot);

[RegisterComponent, Access(typeof(RiftPocketSystem))]
public sealed partial class RiftPocketLinkComponent : Component
{
    [DataField]
    public string EntryFixture = "rift-entry";

    [DataField]
    public Dictionary<EntProtoId, float> Mobs = new()
    {
        { "MobHeadcrabStationBlackM", 5f },
        { "MobHoundeyeStationBlackM", 3f },
        { "MobVortigauntStationBlackM", 1f },
    };

    [DataField]
    public int InitialMobs = 2;

    [DataField]
    public int MaxAlive = 8;

    [DataField]
    public int MiddleMobs = 2;

    [DataField]
    public int CoreGuards = 3;

    [DataField]
    public TimeSpan RespawnInterval = TimeSpan.FromSeconds(60);

    [DataField]
    public TimeSpan ReturnDelay = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan EmptyCloseDelay = TimeSpan.FromSeconds(6);

    [DataField]
    public SoundSpecifier? EnterSound = new SoundPathSpecifier("/Audio/_BlackM/Effects/RiftHotspot/portal_spawn.ogg");

    [DataField]
    public SoundSpecifier? SpitSound = new SoundPathSpecifier("/Audio/_BlackM/Effects/RiftHotspot/portal_spawn.ogg");

    [DataField]
    public SoundSpecifier? BeamSound = new SoundPathSpecifier("/Audio/Effects/Lightning/lightningshock.ogg");

    [DataField]
    public SoundSpecifier? ShatterSound = new SoundCollectionSpecifier("GlassBreak");

    [DataField]
    public SoundSpecifier? CollapseSound = new SoundPathSpecifier("/Audio/_BlackM/Effects/RiftHotspot/portal_close.ogg");

    [DataField]
    public SoundSpecifier? LeapSound = new SoundPathSpecifier("/Audio/_BlackM/Effects/RiftHotspot/portal_spawn.ogg");

    [ViewVariables]
    public EntityUid? Map;

    [ViewVariables]
    public EntityUid? Grid;
}

[RegisterComponent, Access(typeof(RiftPocketSystem))]
public sealed partial class RiftPocketComponent : Component
{
    [ViewVariables]
    public EntityUid Hotspot;

    [ViewVariables]
    public EntityUid Grid;

    [ViewVariables]
    public Vector2 Arrival;

    [ViewVariables]
    public EntityUid? Core;

    [ViewVariables]
    public Vector2 CorePosition;

    [ViewVariables]
    public List<Vector2> IslandCenters = new();

    [ViewVariables]
    public List<List<Vector2>> IslandSpots = new();

    [ViewVariables]
    public HashSet<EntityUid> Alive = new();

    [ViewVariables]
    public TimeSpan NextRespawn;

    [ViewVariables]
    public TimeSpan? CloseAt;

    [ViewVariables]
    public bool CoreDestroyed;
}

[RegisterComponent, Access(typeof(RiftPocketSystem))]
public sealed partial class RiftPocketOccupantComponent : Component
{
    [ViewVariables]
    public EntityUid Hotspot;

    [ViewVariables]
    public EntityUid Map;
}
