using System.Numerics;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Movement.Events;
using Content.Shared.Research.Prototypes;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Storage;
using Content.Shared._BlackM.Vehicles.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._BlackM.Mining;

[RegisterComponent]
public sealed partial class BMMineStationComponent : Component
{
    [DataField]
    public int Width = 80;

    [DataField]
    public int Height = 96;

    [DataField]
    public float OpenChance = 0.40f;

    [DataField]
    public int SmoothIterations = 5;

    [DataField]
    public int MinCaveSize = 8;

    [DataField]
    public ResPath LandingMap = new("/Maps/_BlackM/Mining/landing.yml");

    [DataField]
    public int Seed;

    [DataField]
    public string FloorTile = "FloorCave";

    [DataField]
    public EntProtoId Rock = "WallRock";

    [DataField]
    public EntProtoId Bedrock = "BMMineBedrock";

    [DataField]
    public EntProtoId Entrance = "BMMineEntrance";

    [DataField]
    public EntProtoId Geyser = "BMMineGeyser";

    [DataField]
    public int GeyserCount = 5;

    [DataField]
    public float GeyserSpacing = 12f;

    [DataField]
    public float VeinDensity = 1f / 45f;

    [DataField]
    public List<BMMineOreEntry> Ores = new()
    {
        new() { Rock = "WallRockCoal", Weight = 30, MinDepth = 0f, MinSize = 6, MaxSize = 14 },
        new() { Rock = "WallRockTin", Weight = 30, MinDepth = 0f, MinSize = 5, MaxSize = 12 },
        new() { Rock = "WallRockSalt", Weight = 6, MinDepth = 0f, MaxDepth = 0.6f, MinSize = 3, MaxSize = 7 },
        new() { Rock = "WallRockQuartz", Weight = 18, MinDepth = 0.15f, MinSize = 4, MaxSize = 9 },
        new() { Rock = "WallRockSilver", Weight = 12, MinDepth = 0.3f, MinSize = 3, MaxSize = 7 },
        new() { Rock = "WallRockGold", Weight = 10, MinDepth = 0.4f, MinSize = 3, MaxSize = 6 },
        new() { Rock = "WallRockPlasma", Weight = 8, MinDepth = 0.45f, MinSize = 3, MaxSize = 6 },

        new() { Rock = "WallRockUranium", Weight = 12, MinDepth = 0.45f, MinSize = 4, MaxSize = 8 },
        new() { Rock = "WallRockArtifactFragment", Weight = 3, MinDepth = 0.55f, MinSize = 1, MaxSize = 2 },
        new() { Rock = "WallRockDiamond", Weight = 4, MinDepth = 0.65f, MinSize = 1, MaxSize = 3 },
    };

    [DataField]
    public List<BMMineMobEntry> Mobs = new();

    [DataField]
    public List<string> PreferredEntranceTiles = new();

    [DataField]
    public int EntranceDoorClearance = 3;

    [DataField]
    public bool AutoPlaceEntrance = true;

    [DataField]
    public int EntranceHalfSize = 1;

    [DataField]
    public BMMineCollapseSettings Collapse = new();

    [ViewVariables]
    public EntityUid? Mine;

    [ViewVariables]
    public EntityUid? EntranceEntity;
}

[DataDefinition]
public sealed partial class BMMineOreEntry
{
    [DataField(required: true)]
    public EntProtoId Rock;

    [DataField]
    public float Weight = 1f;

    [DataField]
    public float MinDepth;

    [DataField]
    public float MaxDepth = 1f;

    [DataField]
    public int MinSize = 3;

    [DataField]
    public int MaxSize = 8;
}

[DataDefinition]
public sealed partial class BMMineMobEntry
{
    [DataField(required: true)]
    public EntProtoId Proto;

    [DataField]
    public int Count = 1;

    [DataField]
    public float MinDepth = 0.6f;

    [DataField]
    public int GroupMin = 1;

    [DataField]
    public int GroupMax = 1;

    [DataField]
    public int GroupRadius = 2;
}

[DataDefinition]
public sealed partial class BMMineCollapseSettings
{
    [DataField]
    public int ThresholdMin = 10;

    [DataField]
    public int ThresholdMax = 18;

    [DataField]
    public float StressRadius = 5f;

    [DataField]
    public int DustWarning = 5;

    [DataField]
    public int CreakWarning = 2;

    [DataField]
    public float DelayMin = 2.5f;

    [DataField]
    public float DelayMax = 4f;

    [DataField]
    public float RadiusMin = 2.5f;

    [DataField]
    public float RadiusMax = 5f;

    [DataField]
    public float FillChanceCore = 0.9f;

    [DataField]
    public float FillChanceEdge = 0.45f;

    [DataField]
    public float DirectHitDamageMin = 25f;

    [DataField]
    public float DirectHitDamageMax = 45f;

    [DataField]
    public float GrazeChance = 0.5f;

    [DataField]
    public float GrazeDamage = 12f;

    [DataField]
    public float KnockdownSeconds = 4f;

    [DataField]
    public EntProtoId Rubble = "BMMineRubble";

    [DataField]
    public EntProtoId GasCloud = "MineCollapseGas";

    [DataField]
    public int CollapseSupportLoad = 5;

    [DataField]
    public int BrokenSupportStress = 4;

    [DataField]
    public float StressDecayMinutes = 15f;

    [DataField]
    public SoundSpecifier DustSound = new SoundPathSpecifier("/Audio/Effects/break_stone.ogg", AudioParams.Default.WithVolume(-10f).WithPitchScale(0.6f));

    [DataField]
    public SoundSpecifier CreakSound = new SoundPathSpecifier("/Audio/Effects/stonedoor_openclose.ogg", AudioParams.Default.WithVolume(-2f).WithPitchScale(0.55f));

    [DataField]
    public SoundSpecifier CollapseSound = new SoundPathSpecifier("/Audio/Effects/break_stone.ogg", AudioParams.Default.WithVolume(6f).WithPitchScale(0.7f).WithMaxDistance(20f));
}

[RegisterComponent]
public sealed partial class BMMineLandingLayoutComponent : Component
{
    [DataField(required: true)]
    public Vector2i Center;

    [DataField]
    public int Radius = 3;
}

[RegisterComponent]
public sealed partial class BMMineMapComponent : Component
{
    [ViewVariables]
    public EntityUid? Station;

    [ViewVariables]
    public EntityUid? Entrance;

    [ViewVariables]
    public EntityUid? Exit;

    [ViewVariables]
    public Vector2i Landing;

    [ViewVariables]
    public int LandingRadius = 3;

    [ViewVariables]
    public Vector2i Origin;

    [ViewVariables]
    public int Width;

    [ViewVariables]
    public int Height;

    [ViewVariables]
    public int Seed;

    [ViewVariables]
    public BMMineCollapseSettings Collapse = new();

    [ViewVariables]
    public EntProtoId Rock = "WallRock";

    [ViewVariables]
    public int Threshold = 15;

    [ViewVariables]
    public List<BMMineStressPoint> Stress = new();

    [ViewVariables]
    public List<BMMinePendingCollapse> Pending = new();

    [ViewVariables]
    public int Collapses;
}

public record struct BMMineStressPoint
{
    public Vector2i Tile;

    public TimeSpan Time;

    public int Weight;

    public BMMineStressPoint(Vector2i tile, TimeSpan time, int weight)
    {
        Tile = tile;
        Time = time;
        Weight = weight;
    }
}

public record struct BMMinePendingCollapse
{
    public Vector2i Center;

    public float Radius;

    public TimeSpan At;

    public bool Rumbled;

    public BMMinePendingCollapse(Vector2i center, float radius, TimeSpan at)
    {
        Center = center;
        Radius = radius;
        At = at;
        Rumbled = false;
    }
}

[RegisterComponent]
public sealed partial class BMMineSupportComponent : Component
{
    [DataField]
    public float Radius = 3f;

    [DataField]
    public int MaxLoad = 25;

    [DataField]
    public int Load;

    [DataField]
    public EntProtoId? BrokenSpawn;

    [DataField]
    public int BrokenSpawnCount = 1;

    [DataField]
    public EntProtoId? WreckSpawn;

    [DataField]
    public SoundSpecifier BreakSound = new SoundPathSpecifier("/Audio/Effects/break_stone.ogg");
}

[RegisterComponent]
public sealed partial class BMMineRockComponent : Component;

[RegisterComponent]
public sealed partial class BMMineEntranceComponent : Component
{
    [DataField]
    public bool Down = true;

    [DataField]
    public float Delay = 3f;

    [DataField]
    public SoundSpecifier? Sound = new SoundPathSpecifier("/Audio/Effects/stonedoor_openclose.ogg");

    [ViewVariables]
    public EntityUid? Mine;

    [DataField]
    public EntProtoId? Overlay;
}

[RegisterComponent]
public sealed partial class BMMineEntranceMarkerComponent : Component;

[Serializable, NetSerializable]
public sealed partial class BMMineTravelDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public enum BMMineSupportVisuals : byte
{
    Damaged,
}

[RegisterComponent]
public sealed partial class BMMineKitComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Spawn;

    [DataField]
    public float Delay = 3f;

    [DataField]
    public SoundSpecifier? Sound = new SoundPathSpecifier("/Audio/Items/ratchet.ogg");

    [DataField]
    public bool AlignToUser;

    [DataField]
    public bool RequiresGeyser;

    [DataField]
    public bool Overhead;
}

[Serializable, NetSerializable]
public sealed partial class BMMineKitDoAfterEvent : DoAfterEvent
{
    [DataField]
    public NetCoordinates Location;

    private BMMineKitDoAfterEvent()
    {
    }

    public BMMineKitDoAfterEvent(NetCoordinates location)
    {
        Location = location;
    }

    public override DoAfterEvent Clone() => this;
}

[Serializable, NetSerializable]
public enum BMCagePhase : byte
{
    Parked,

    Boarding,

    Departing,

    Away,

    Arriving,

    Unloading,

    Returning,
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BMMineCageComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Top = true;

    [DataField, AutoNetworkedField]
    public BMCagePhase Phase = BMCagePhase.Parked;

    [DataField, AutoNetworkedField]
    public TimeSpan PhaseStart;

    [DataField, AutoNetworkedField]
    public float PhaseLength;

    [DataField]
    public float BoardingTime = 1.4f;

    [DataField]
    public float TravelTime = 2.6f;

    [DataField]
    public float UnloadTime = 0.6f;

    [DataField]
    public float ReturnTime = 2.2f;

    [DataField]
    public List<Vector2> Slots = new()
    {
        new Vector2(0f, -0.1f),
        new Vector2(-0.25f, -0.12f),
        new Vector2(0.25f, -0.12f),
    };

    [DataField(required: true)]
    public ResPath Rsi;

    [DataField]
    public List<string> ParkedLayers = new() { "car", "carlamp" };

    [DataField]
    public List<string> CarStates = new() { "car", "carlamp" };

    [DataField]
    public string GateState = "gate";

    [DataField]
    public string GateCloseState = "gate-close";

    [DataField]
    public string GateOpenState = "gate-open";

    [DataField]
    public float RiseHeight = 1.7f;

    [DataField]
    public float SinkDepth = 0.5f;

    [DataField]
    public string? MaskState = "mask";

    [DataField]
    public SoundSpecifier? DepartSound = new SoundPathSpecifier("/Audio/_BlackM/Elevator/ride.ogg",
        AudioParams.Default.WithVolume(-3f).WithMaxDistance(12f));

    [DataField]
    public SoundSpecifier? ArriveSound = new SoundPathSpecifier("/Audio/Effects/stonedoor_openclose.ogg",
        AudioParams.Default.WithPitchScale(0.8f));

    [ViewVariables]
    public List<EntityUid> Riders = new();

    [ViewVariables]
    public List<EntityUid> Cargo = new();

    [DataField]
    public float CargoRange = 1.5f;

    [DataField]
    public int MaxCargo = 20;

    [ViewVariables]
    public EntityUid? Partner;

    [ViewVariables]
    public EntityUid? ReservedBy;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BMMineRiderComponent : Component
{
    [AutoNetworkedField]
    public EntityUid? Cage;

    [AutoNetworkedField]
    public Vector2 Slot;

    [ViewVariables]
    public EntityUid? Pulling;
}

[ByRefEvent]
public readonly record struct BMMineRiderStartedEvent(EntityUid Rider);

[ByRefEvent]
public readonly record struct BMMineRiderStoppedEvent(EntityUid Rider);

public sealed partial class BMMineDrillToggleActionEvent : InstantActionEvent;

[RegisterComponent]
public sealed partial class BMAntlionComponent : Component
{
    [DataField] public string BaseLayer = "movement";

    [DataField] public string GlowLayer = "movementglow";

    [DataField] public string ActionLayer = "action";

    [DataField] public string ActionGlowLayer = "actionglow";

    [DataField] public string AttackState = "attack";

    [DataField] public string ScreamState = "scream";

    [DataField] public string SpitState = "spit";

    [DataField] public string GlowSuffix = "-glow";

    [DataField] public float AttackLength = 0.4f;

    [DataField] public float ScreamLength = 0.6f;

    [DataField] public float SpitLength = 0.5f;

    [DataField] public SoundSpecifier? ScreamSound = new SoundPathSpecifier("/Audio/Voice/Arachnid/arachnid_scream.ogg",
        AudioParams.Default.WithVariation(0.15f).WithVolume(2f));

    [DataField] public TimeSpan ScreamCooldown = TimeSpan.FromSeconds(8);

    [DataField] public float HurtScreamChance = 0.5f;

    [DataField] public float AlertRange = 7f;

    [DataField] public bool GnawSupports = true;

    [DataField] public float SupportSeekRange = 8f;

    [DataField] public float GnawRange = 1.3f;

    [DataField] public TimeSpan GnawInterval = TimeSpan.FromSeconds(2);

    [DataField] public int GnawLoad = 2;

    [DataField] public SoundSpecifier? GnawSound = new SoundPathSpecifier("/Audio/Weapons/Xeno/alien_claw_flesh2.ogg",
        AudioParams.Default.WithVariation(0.15f).WithVolume(-2f));

    public TimeSpan NextScream;
    public TimeSpan NextAlertCheck;
    public TimeSpan NextGnaw;
    public bool Alerted;

    public BMAntlionAnim? Playing;

    public TimeSpan PlayingEnd;
}

[Serializable, NetSerializable]
public enum BMAntlionAnim : byte
{
    Attack,
    Scream,
    Spit,
}

[Serializable, NetSerializable]
public sealed class BMAntlionAnimEvent(NetEntity antlion, BMAntlionAnim anim) : EntityEventArgs
{
    public NetEntity Antlion = antlion;
    public BMAntlionAnim Anim = anim;
}

[RegisterComponent]
public sealed partial class BMAcidSpitComponent : Component
{
    [DataField] public EntProtoId? Pool = "BMAntlionAcidPool";

    [DataField] public SoundSpecifier? HitSound = new SoundPathSpecifier("/Audio/Effects/sizzle.ogg",
        AudioParams.Default.WithVariation(0.15f).WithVolume(-2f));

    public bool Spawned;
}

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class BMAntlionCocoonComponent : Component
{
    [DataField(required: true)] public EntProtoId Spawn;

    [DataField] public float TriggerRange = 1f;

    [DataField] public bool HatchOnDamage = true;

    [DataField] public TimeSpan? AutoHatchDelay;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? AutoHatchAt;

    [DataField] public TimeSpan SpawnDelay = TimeSpan.FromSeconds(0.7);

    [DataField] public TimeSpan HatchLength = TimeSpan.FromSeconds(1.2);

    [DataField] public TimeSpan? HuskLifetime = TimeSpan.FromMinutes(5);

    [DataField] public SoundSpecifier? CrackSound = new SoundPathSpecifier("/Audio/Voice/Slime/slime_squish.ogg",
        AudioParams.Default.WithVariation(0.1f));

    [DataField] public SoundSpecifier? BurstSound = new SoundPathSpecifier("/Audio/Effects/gib1.ogg",
        AudioParams.Default.WithVariation(0.1f).WithVolume(-2f));

    [DataField] public BMCocoonState State = BMCocoonState.Idle;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan HatchStart;

    [DataField] public bool Spawned;
    public TimeSpan NextCheck;
}

[Serializable, NetSerializable]
public enum BMCocoonVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum BMCocoonState : byte
{
    Idle,
    Hatching,
    Empty,
}

[RegisterComponent]
public sealed partial class BMAntlionBuilderComponent : Component
{
    [DataField] public float FleeRange = 6f;

    [DataField] public float FleeDistance = 8f;

    [DataField] public float BuildRange = 6f;

    [DataField] public int MaxResin = 40;

    [DataField] public float NestRange = 6f;

    [DataField] public int MaxCocoons = 3;

    [DataField] public TimeSpan CocoonCooldown = TimeSpan.FromSeconds(120);

    [DataField] public TimeSpan BuildTime = TimeSpan.FromSeconds(4);

    [DataField] public float LandingClearance = 3f;

    [DataField] public EntProtoId Resin = "BMAntlionResin";

    [DataField] public EntProtoId Cocoon = "BMAntlionCocoon";

    [DataField] public SoundSpecifier? BuildSound = new SoundPathSpecifier("/Audio/Voice/Slime/slime_squish.ogg",
        AudioParams.Default.WithVariation(0.2f).WithVolume(-4f));

    public TimeSpan NextCocoon;
    public TimeSpan BuildEnds;
    public TimeSpan NextBuildAnim;
    public Vector2i BuildTile;
    public bool Building;
    public Vector2i? DigTarget;
    public Dictionary<Vector2i, Vector2i> Plan = new();
}

[RegisterComponent]
public sealed partial class BMAntlionResinComponent : Component
{
}

[RegisterComponent]
public sealed partial class BMMineActivityComponent : Component
{
    [DataField] public EntityUid? Core;
}

[RegisterComponent]
public sealed partial class BMAntlionDraggerComponent : Component
{
    [DataField] public float SeekRange = 9f;

    [DataField] public float DropRange = 2.5f;

    [DataField] public float GrabRange = 1.2f;

    [DataField] public float SpeedModifier = 0.55f;

    [DataField] public TimeSpan GiveUp = TimeSpan.FromSeconds(180);

    [DataField] public TimeSpan Cooldown = TimeSpan.FromSeconds(20);

    [DataField] public TimeSpan DigTime = TimeSpan.FromSeconds(2.5);

    [DataField] public TimeSpan StepTimeout = TimeSpan.FromSeconds(3);

    [DataField] public float RockPenalty = 1.5f;

    [DataField] public SoundSpecifier? DigSound = new SoundPathSpecifier("/Audio/Effects/break_stone.ogg",
        AudioParams.Default.WithVariation(0.2f).WithVolume(-3f));

    [ViewVariables] public EntityUid? Victim;

    [ViewVariables] public TimeSpan Started;

    [ViewVariables] public TimeSpan NextGrab;

    [ViewVariables] public Vector2i? DigTile;

    [ViewVariables] public TimeSpan DigEnds;

    [ViewVariables] public Vector2i? StepTile;

    [ViewVariables] public TimeSpan StepEnds;

    [ViewVariables] public HashSet<Vector2i> Visited = new();
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BMAntlionDraggedComponent : Component
{
    [DataField, AutoNetworkedField] public EntityUid? Dragger;
}

[RegisterComponent]
public sealed partial class BMAntlionCoreComponent : Component
{
    [DataField] public EntityUid? Worker;
    [DataField] public int TerritoryRadius = 9;

    [ViewVariables] public HashSet<Vector2i> Tunnel = new();
}

[RegisterComponent]
public sealed partial class BMAntlionExcavatorComponent : Component
{
    [DataField] public EntityUid? Core;

    [DataField] public TimeSpan DigTime = TimeSpan.FromSeconds(8);

    [DataField] public TimeSpan ClaimTime = TimeSpan.FromSeconds(3);

    [DataField] public TimeSpan StartDelay = TimeSpan.FromMinutes(6);

    [DataField] public TimeSpan DigCooldown = TimeSpan.FromSeconds(22);

    [DataField] public TimeSpan ClaimCooldown = TimeSpan.FromSeconds(6);

    [DataField] public float BaseSlowdown = 2f;

    [DataField] public int SlowdownDistance = 20;

    [ViewVariables] public TimeSpan NextDig;

    [DataField] public int StopDistance = 5;

    [DataField] public int MaxTunnel = 400;

    [DataField] public float Wander = 2.5f;

    [DataField] public int PlanSize = 3;

    [DataField] public SoundSpecifier? DigSound = new SoundPathSpecifier("/Audio/Effects/break_stone.ogg",
        AudioParams.Default.WithVariation(0.2f).WithVolume(-3f));
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class CollapseGasComponent : Component
{
    [DataField]
    public float Volume = 32f;

    [DataField]
    public float SeedRadius = 2.5f;

    [DataField]
    public int MaxTiles = 110;

    [DataField]
    public float Spread = 0.2f;

    [DataField]
    public float Decay = 0.01f;

    [DataField]
    public float FadeDecay = 0.06f;

    [DataField]
    public float Lifetime = 70f;

    [DataField]
    public float MinDensity = 0.04f;

    [DataField]
    public TimeSpan StepInterval = TimeSpan.FromSeconds(0.5);

    [DataField]
    public TimeSpan DamageInterval = TimeSpan.FromSeconds(1);

    [DataField]
    public float DamageThreshold = 0.1f;

    [DataField]
    public float MaxDamageDensity = 1.5f;

    [DataField]
    public DamageSpecifier Damage = new()
    {
        DamageDict = new()
        {
            { "Poison", 1.2 },
            { "Asphyxiation", 1.6 },
        },
    };

    [DataField]
    public float CoughChance = 0.3f;

    [DataField]
    public string CoughEmote = "Cough";

    [DataField]
    public TimeSpan WarningCooldown = TimeSpan.FromSeconds(6);

    [AutoNetworkedField, AutoPausedField]
    public TimeSpan StartTime;

    [AutoPausedField]
    public TimeSpan NextStep;

    [AutoPausedField]
    public TimeSpan NextDamage;

    [AutoNetworkedField]
    public List<Vector2i> Tiles = new();

    [AutoNetworkedField]
    public List<byte> Levels = new();

    public Dictionary<Vector2i, float> Cells = new();

    public Dictionary<EntityUid, TimeSpan> Warned = new();
}

public static class CollapseGasMath
{
    public const float LevelScale = 1.6f;

    public static byte Encode(float density) =>
        (byte) Math.Clamp(MathF.Round(density / LevelScale * 255f), 0f, 255f);

    public static float Decode(byte level) => level / 255f * LevelScale;
}

public static class MineFuelMath
{
    public static float PerItem(PhysicalCompositionComponent composition, Dictionary<ProtoId<MaterialPrototype>, float> fuels)
    {
        var perItem = 0f;
        foreach (var (material, amount) in composition.MaterialComposition)
        {
            if (fuels.TryGetValue(material, out var seconds))
                perItem += seconds * amount / 100f;
        }

        return perItem;
    }
}

[RegisterComponent]
public sealed partial class BMAntlionTargetComponent : Component
{
    [DataField]
    public float BiteDamage = 40f;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BMMineWireNodeComponent : Component
{
    [DataField, AutoNetworkedField]
    public Vector2 WireOffset = new(0f, 0f);

    [AutoNetworkedField, ViewVariables]
    public EntityUid? Link;
}

[RegisterComponent]
public sealed partial class BMMineLampComponent : Component
{
    [DataField]
    public bool Enabled = true;

    [DataField]
    public SoundSpecifier ToggleSound = new SoundPathSpecifier("/Audio/Machines/machine_switch.ogg");
}

[Serializable, NetSerializable]
public enum BMMineLampVisuals : byte
{
    Lit,
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BMMineTurretComponent : Component
{
    [DataField]
    public float Range = 7f;

    [DataField]
    public float ScanInterval = 0.4f;

    [DataField]
    public float SafetyRadius = 0.6f;

    [DataField]
    public float RotationSpeed = 240f;

    [DataField]
    public float FireTolerance = 7f;

    [DataField]
    public float SweepArc = 60f;

    [DataField]
    public float SweepPeriod = 7f;

    [DataField]
    public float RecoilDistance = 0.07f;

    [DataField]
    public float RecoilTime = 0.12f;

    [DataField]
    public SoundSpecifier? AcquireSound = new SoundPathSpecifier("/Audio/Effects/double_beep.ogg", AudioParams.Default.WithVolume(-4f));

    [ViewVariables, AutoNetworkedField]
    public EntityUid? Target;

    [ViewVariables, AutoNetworkedField]
    public bool Active;

    [ViewVariables, AutoNetworkedField]
    public Angle Aim;

    [ViewVariables, AutoNetworkedField]
    public int ShotCount;

    [ViewVariables]
    public TimeSpan NextScan;

    [ViewVariables]
    public Angle? VisualAim;

    [ViewVariables]
    public int? LastShotCount;

    [ViewVariables]
    public float RecoilLeft;
}

public static class BMMineTurretMath
{
    public const int Directions = 32;

    public static int DirectionIndex(Angle screen)
    {
        var t = screen.Theta % Math.Tau;
        if (t < 0)
            t += Math.Tau;
        return (int) Math.Round(t / Math.Tau * Directions) % Directions;
    }

    public static double Normalize(double theta)
    {
        theta %= Math.Tau;
        if (theta > Math.PI)
            theta -= Math.Tau;
        else if (theta < -Math.PI)
            theta += Math.Tau;
        return theta;
    }

    public static double Distance(Angle a, Angle b)
    {
        return Math.Abs(Normalize(b.Theta - a.Theta));
    }

    public static Angle RotateTowards(Angle current, Angle goal, double maxStep)
    {
        var diff = Normalize(goal.Theta - current.Theta);
        if (Math.Abs(diff) <= maxStep)
            return new Angle(Normalize(goal.Theta));
        return new Angle(Normalize(current.Theta + Math.Sign(diff) * maxStep));
    }

    public static Angle SweepGoal(BMMineTurretComponent turret, TimeSpan curTime, int seed)
    {
        var period = Math.Max(1f, turret.SweepPeriod);
        var phase = curTime.TotalSeconds / period * Math.Tau + (seed % 97) * 0.37;
        return Angle.FromDegrees(turret.SweepArc * Math.Sin(phase));
    }
}

public enum BMMineTurretLayers : byte
{
    Head,
    HeadLights,
    Flash,
}

[Serializable, NetSerializable]
public enum BMMineTurretVisuals : byte
{
    Powered,
}

[RegisterComponent]
public sealed partial class BMMineDrillComponent : Component
{
    [DataField]
    public Dictionary<ProtoId<MaterialPrototype>, float> Fuels = new()
    {
        { "Coal", 60f },
    };

    [DataField]
    public float MaxFuel = 600f;

    [DataField]
    public float Fuel;

    [DataField]
    public bool DrillOn;

    [DataField]
    public float HeadBurn = 0.3f;

    [DataField]
    public EntProtoId ToggleAction = "ActionBMMineDrillToggle";

    [DataField]
    public EntityUid? ToggleActionEntity;

    [DataField]
    public SoundSpecifier HeadOnSound = new SoundPathSpecifier("/Audio/Machines/machine_switch.ogg");

    [DataField]
    public float IdleBurn = 0.2f;

    [DataField]
    public float MoveBurn = 0.5f;

    [DataField]
    public float RockBurn = 1f;

    [DataField]
    public float CutStart = 0.3f;

    [DataField]
    public float CutReach = 2.3f;

    [DataField]
    public float CutHalfWidth = 1.3f;

    [DataField]
    public float CutInterval = 0.25f;

    [DataField]
    public int RocksPerCut = 4;

    [DataField]
    public int RocksPerStress = 3;

    [DataField]
    public float CollectRadius = 1.4f;

    [DataField]
    public float GrindDamage = 10f;

    [DataField]
    public float GrindInterval = 0.5f;

    [DataField]
    public float AutoFeedBelow = 120f;

    [DataField]
    public SoundSpecifier DrillSound = new SoundPathSpecifier("/Audio/Effects/break_stone.ogg", AudioParams.Default.WithVolume(-2f).WithPitchScale(0.7f));

    [DataField]
    public float DrillSoundInterval = 0.6f;

    [DataField]
    public SoundSpecifier FuelSound = new SoundPathSpecifier("/Audio/Effects/fire.ogg", AudioParams.Default.WithVolume(-4f));

    [DataField]
    public SoundSpecifier StallSound = new SoundPathSpecifier("/Audio/Machines/machine_switch.ogg");

    [ViewVariables]
    public BMMineDrillState State = BMMineDrillState.Off;

    [ViewVariables]
    public int RockCounter;

    [ViewVariables]
    public TimeSpan NextCut;

    [ViewVariables]
    public TimeSpan LastWork;

    [ViewVariables]
    public TimeSpan NextDrillSound;

    [ViewVariables]
    public TimeSpan NextGrind;

    [ViewVariables]
    public TimeSpan NextFullPopup;
}

[RegisterComponent]
public sealed partial class BMMineDrillCutComponent : Component;

[Serializable, NetSerializable]
public enum BMMineDrillVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum BMMineDrillState : byte
{
    Off,
    Idle,
    Drilling,
    Moving,
    Spinning,
    SpinningMoving,
}

[RegisterComponent]
public sealed partial class BMMineGeyserComponent : Component
{
    [DataField]
    public float EruptIntervalMin = 20f;

    [DataField]
    public float EruptIntervalMax = 45f;

    [DataField]
    public float EruptDuration = 4f;

    [DataField]
    public float EruptHeat = 5f;

    [DataField]
    public float BurnInterval = 0.5f;

    [DataField]
    public float BurnRange = 0.75f;

    [DataField]
    public SoundSpecifier EruptSound = new SoundPathSpecifier("/Audio/Items/hiss.ogg", AudioParams.Default.WithVolume(2f).WithPitchScale(0.6f).WithMaxDistance(12f));

    [DataField]
    public float ReserveMin = 1800f;

    [DataField]
    public float ReserveMax = 3600f;

    [DataField]
    public float RegenRate;

    [DataField]
    public float EruptCost = 2f;

    [ViewVariables]
    public float Reserve = -1f;

    [ViewVariables]
    public float MaxReserve;

    [ViewVariables]
    public bool Dry;

    [ViewVariables]
    public TimeSpan NextEruption;

    [ViewVariables]
    public TimeSpan EruptionEnds;

    [ViewVariables]
    public bool Erupting;

    [ViewVariables]
    public TimeSpan NextBurn;
}

[Serializable, NetSerializable]
public enum BMGeyserVisuals : byte
{
    Dry,
}

[RegisterComponent]
public sealed partial class BMMineGeneratorComponent : Component
{
    [DataField]
    public bool Geothermal;

    [DataField]
    public Dictionary<ProtoId<MaterialPrototype>, float> Fuels = new()
    {
        { "Coal", 60f },
        { "Wood", 15f },
    };

    [DataField]
    public float MaxFuel = 900f;

    [DataField]
    public float Fuel;

    [DataField]
    public bool Enabled;

    [DataField]
    public int Capacity = 40;

    [DataField]
    public float Range = 12f;

    [DataField]
    public float WarmupTime = 6f;

    [DataField]
    public float MinPressure = 0.5f;

    [DataField]
    public SoundSpecifier StartSound = new SoundPathSpecifier("/Audio/Machines/generator-tug-2.ogg");

    [DataField]
    public SoundSpecifier StopSound = new SoundPathSpecifier("/Audio/Machines/machine_switch.ogg");

    [DataField]
    public SoundSpecifier FuelSound = new SoundPathSpecifier("/Audio/Effects/fire.ogg", AudioParams.Default.WithVolume(-4f));

    [DataField]
    public SoundSpecifier ToggleSound = new SoundPathSpecifier("/Audio/Machines/machine_switch.ogg");

    [ViewVariables]
    public float Pressure;

    [ViewVariables]
    public int Load;

    [ViewVariables]
    public bool GeneratorRunning;

    [ViewVariables]
    public EntityUid? Geyser;
}

[RegisterComponent]
public sealed partial class BMSteamConsumerComponent : Component
{
    [DataField]
    public int Load = 1;

    [ViewVariables]
    public bool Powered;

    [ViewVariables]
    public EntityUid? Engine;
}

[RegisterComponent]
public sealed partial class BMMineOreRefinerComponent : Component
{
    [DataField]
    public Dictionary<ProtoId<MaterialPrototype>, ProtoId<MaterialPrototype>> Refines = new()
    {
        { "RawIron", "Steel" },
        { "RawQuartz", "Glass" },
        { "RawGold", "Gold" },
        { "RawSilver", "Silver" },
        { "RawPlasma", "Plasma" },
        { "RawUranium", "Uranium" },
    };

    [DataField]
    public SoundSpecifier? RefineSound = new SoundPathSpecifier("/Audio/Effects/break_stone.ogg", AudioParams.Default.WithVolume(-8f).WithPitchScale(1.3f));
}

[RegisterComponent]
public sealed partial class BMMineConveyorComponent : Component
{
}

[RegisterComponent]
public sealed partial class BMMineCanaryComponent : Component
{
    [DataField]
    public float NervousRatio = 0.45f;

    [DataField]
    public float PanicRatio = 0.75f;

    [DataField]
    public SoundSpecifier ChirpSound = new SoundPathSpecifier("/Audio/Animals/nymph_chirp.ogg", AudioParams.Default.WithVolume(-6f).WithPitchScale(1.5f).WithVariation(0.1f));

    [ViewVariables]
    public BMCanaryMood Mood = BMCanaryMood.Calm;

    [ViewVariables]
    public TimeSpan NextCheck;

    [ViewVariables]
    public TimeSpan NextChirp;
}

[Serializable, NetSerializable]
public enum BMCanaryMood : byte
{
    Calm,
    Nervous,
    Panic,
}

[Serializable, NetSerializable]
public enum BMCanaryVisuals : byte
{
    Mood,
}

[Serializable, NetSerializable]
public enum BMSteamVisuals : byte
{
    Running,
}

[RegisterComponent]
public sealed partial class BMMineDeconstructableComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Kit;

    [DataField]
    public float Delay = 4f;
}

[Serializable, NetSerializable]
public sealed partial class BMMineDeconstructDoAfterEvent : Content.Shared.DoAfter.SimpleDoAfterEvent
{
}

[Prototype("bmMineStage")]
public sealed partial class BMMineStagePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField]
    public LocId? Hint;

    [DataField]
    public int Order;

    [DataField]
    public List<ProtoId<LatheRecipePrototype>> Recipes = new();
}
