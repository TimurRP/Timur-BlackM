using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._BlackM.RiftHotspot;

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
    public TimeSpan FirstSpawnDelay = TimeSpan.FromSeconds(20);

    [DataField]
    public TimeSpan MinSpawnInterval = TimeSpan.FromSeconds(20);

    [DataField]
    public TimeSpan MaxSpawnInterval = TimeSpan.FromSeconds(40);

    [DataField]
    public int MinBatch = 1;

    [DataField]
    public int MaxBatch = 2;

    [DataField]
    public int SpawnBudget = 8;

    [DataField]
    public int MaxAlive = 3;

    [DataField]
    public int SpawnRadius = 3;

    [DataField]
    public TimeSpan FlightDuration = TimeSpan.FromSeconds(1.1);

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
