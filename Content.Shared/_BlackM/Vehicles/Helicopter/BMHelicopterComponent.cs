using System.Numerics;
using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._BlackM.Vehicles.Helicopter;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class BMHelicopterComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Pilot;

    [ViewVariables]
    public EntityUid? Interior;

    [ViewVariables]
    public EntityUid? InteriorMap;

    [DataField]
    public TimeSpan EnterDelay = TimeSpan.FromSeconds(1.5);

    [DataField]
    public TimeSpan PutInDelay = TimeSpan.FromSeconds(3);

    [DataField]
    public TimeSpan JumpDelay = TimeSpan.FromSeconds(1.2);

    [DataField]
    public float JumpMaxSpeed = 6f;

    [DataField]
    public float ParachuteTimeLow = 4f;

    [DataField]
    public float ParachuteTimeHigh = 10f;

    [DataField]
    public float ParachuteHeightLow = 3.5f;

    [DataField]
    public float ParachuteHeightHigh = 9f;

    [DataField]
    public float ParachuteInherit = 0.6f;

    [DataField]
    public float ParachuteSteer = 1.6f;

    [DataField]
    public int ParachuteSearchRadius = 4;

    #region Altitude

    [DataField, AutoNetworkedField]
    public float ClimbFrom = 1f;

    [DataField, AutoNetworkedField]
    public float ClimbTo = 1f;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan ClimbStart;

    [DataField, AutoNetworkedField]
    public float ClimbDuration;

    [DataField, AutoNetworkedField]
    public float ClimbTime = 5f;

    [ViewVariables]
    public bool PendingLanding;

    [ViewVariables]
    public bool PendingEmergency;

    [ViewVariables]
    public bool PilotDied;

    [ViewVariables]
    public bool Hidden;

    [DataField]
    public float HighZoom = 2.6f;

    [DataField]
    public float HighPvsScale = 2.6f;

    [DataField, AutoNetworkedField]
    public float CabinZoomGround = 0.75f;

    [DataField, AutoNetworkedField]
    public float CabinZoomLow = 1.05f;

    [DataField, AutoNetworkedField]
    public float CabinZoomHigh = 1.7f;

    #endregion

    #region Rockets

    [DataField, AutoNetworkedField]
    public int Rockets = 14;

    [DataField, AutoNetworkedField]
    public int MaxRockets = 14;

    [DataField, AutoNetworkedField]
    public bool RocketsArmed;

    [DataField, AutoNetworkedField]
    public TimeSpan RocketCooldown = TimeSpan.FromSeconds(0.6);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan NextRocket;

    [DataField]
    public EntProtoId RocketPrototype = "BlackMHelicopterRocket";

    [DataField]
    public float RocketSpeed = 16f;

    [DataField, AutoNetworkedField]
    public float RocketMinRange = 3.5f;

    [DataField, AutoNetworkedField]
    public float RocketMaxRange = 24f;

    [DataField]
    public float RocketSpread = 1.2f;

    [DataField]
    public float RocketHighSpreadMultiplier = 1.8f;

    [DataField]
    public Vector2 RocketPodOffset = new(1.1f, 0.1f);

    [ViewVariables]
    public int NextPod;

    [DataField]
    public string RocketExplosionType = "Default";

    [DataField]
    public float RocketTotalIntensity = 120f;

    [DataField]
    public float RocketIntensitySlope = 6f;

    [DataField]
    public float RocketMaxIntensity = 30f;

    [DataField]
    public int RocketMaxTileBreak = 1;

    [DataField]
    public TimeSpan RearmTime = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan AutoRearmInterval = TimeSpan.FromSeconds(3);

    [DataField]
    public int AutoRearmStep = 2;

    [ViewVariables]
    public TimeSpan NextAutoRearm;

    [DataField]
    public float RocketMaxLevel = 1.15f;

    [DataField]
    public SoundSpecifier? RocketSound = new SoundPathSpecifier("/Audio/Weapons/Guns/Gunshots/rocket_launcher.ogg", AudioParams.Default.WithVolume(-2f).WithVariation(0.08f));

    [DataField]
    public SoundSpecifier? RocketEmptySound = new SoundPathSpecifier("/Audio/Weapons/Guns/Empty/empty.ogg");

    [DataField]
    public SoundSpecifier? RearmSound = new SoundPathSpecifier("/Audio/Weapons/Guns/MagIn/batrifle_magin.ogg");

    #endregion

    #region Door guns

    [DataField, AutoNetworkedField]
    public int GunAmmo = 600;

    [DataField, AutoNetworkedField]
    public int GunMaxAmmo = 600;

    [DataField]
    public int GunAutoRearmStep = 150;

    [DataField, AutoNetworkedField]
    public float GunFireRate = 9f;

    [DataField]
    public float GunSpeed = 30f;

    [DataField]
    public float GunSpread = 2.2f;

    [DataField]
    public float GunRange = 15f;

    [DataField]
    public float GunArc = 160f;

    [DataField]
    public Vector2 GunMountOffset = new(1.38f, 1.32f);

    [DataField]
    public EntProtoId GunBullet = "BlackMHeliMGBullet";

    [DataField]
    public EntProtoId GunTracer = "BlackMHeliMGTracer";

    [DataField]
    public int GunTracerEvery = 3;

    [DataField]
    public SoundSpecifier? GunSound = new SoundPathSpecifier("/Audio/Weapons/Guns/Gunshots/lmg.ogg", AudioParams.Default.WithVolume(-3f).WithVariation(0.06f));

    [DataField]
    public SoundSpecifier? GunEmptySound = new SoundPathSpecifier("/Audio/Weapons/Guns/Empty/empty.ogg");

    #endregion

    [DataField]
    public float DoorOffset = 1.45f;

    [DataField]
    public float DoorLength = 0.2f;

    [DataField]
    public Vector2[] Footprint = { new(0f, -1.6f), new(-0.7f, -0.4f), new(0.7f, -0.4f), new(0f, 0.9f), new(0f, 2.3f) };

    [DataField, AutoNetworkedField]
    public BMHelicopterState State = BMHelicopterState.Off;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan StateStart;

    [DataField]
    public TimeSpan StartupTime = TimeSpan.FromSeconds(8);

    [DataField]
    public TimeSpan ShutdownTime = TimeSpan.FromSeconds(6);

    [DataField]
    public TimeSpan TakeoffTime = TimeSpan.FromSeconds(3);

    [DataField]
    public TimeSpan LandingTime = TimeSpan.FromSeconds(3);

    [DataField, AutoNetworkedField]
    public bool Spotlight;

    [DataField, AutoNetworkedField]
    public float MaxSpeed = 9f;

    [DataField, AutoNetworkedField]
    public float SlowSpeed = 3f;

    [DataField, AutoNetworkedField]
    public float Acceleration = 4.5f;

    [DataField, AutoNetworkedField]
    public float Drag = 3f;

    [DataField, AutoNetworkedField]
    public float TurnRate = 2.4f;

    [DataField]
    public float LiftHeight = 1.1f;

    [DataField]
    public float LiftScale = 0.1f;

    [DataField]
    public Vector2 ShadowDrift = new(0.9f, -1.6f);

    [DataField]
    public Vector2 RotorOffset = new(0f, 1.22f);

    [DataField]
    public float RotorSpeed = 13f;

    [DataField]
    public float AirborneZoom = 1.9f;

    [DataField]
    public float GroundZoom = 1.3f;

    [DataField]
    public float AirbornePvsScale = 1.8f;

    [DataField]
    public float DownwashRadius = 3.2f;

    [DataField]
    public float DownwashThrow = 2.5f;

    [DataField]
    public TimeSpan DownwashKnockdown = TimeSpan.FromSeconds(1.5);

    [DataField]
    public DamageSpecifier CrashDamage = new();

    [DataField]
    public DamageSpecifier OccupantCrashDamage = new();

    [DataField]
    public EntProtoId ShadowPrototype = "BlackMHelicopterShadow";

    [DataField]
    public string LandedParallax = "BlackMHelicopterLanded";

    [DataField]
    public string FlightParallax = "BlackMHelicopterFlight";

    [DataField]
    public SoundSpecifier? StartSound;

    [DataField]
    public SoundSpecifier? StopSound;

    [DataField]
    public SoundSpecifier? LoopSound;

    [DataField]
    public float LoopVolume = 2f;

    [DataField]
    public float LoopRange = 28f;

    [DataField]
    public float CabinLoopVolume = -3f;

    [DataField]
    public SoundSpecifier? DoorSound = new SoundPathSpecifier("/Audio/Machines/airlock_open.ogg", AudioParams.Default.WithVolume(-4f));

    [DataField]
    public SoundSpecifier? JumpSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg", AudioParams.Default.WithVolume(-4f));

    [DataField]
    public SoundSpecifier? ParachuteOpenSound = new SoundPathSpecifier("/Audio/Items/zip.ogg", AudioParams.Default.WithVolume(-4f));

    [DataField]
    public SoundSpecifier? ParachuteLandSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg", AudioParams.Default.WithVolume(-6f));

    [DataField]
    public SoundSpecifier? TouchdownSound = new SoundCollectionSpecifier("MetalSlam", AudioParams.Default.WithVolume(-6f).WithVariation(0.1f));

    [DataField]
    public SoundSpecifier? CrashSound = new SoundCollectionSpecifier("MetalBreak", AudioParams.Default.WithVariation(0.1f));

    [DataField]
    public SoundSpecifier? SpotlightSound;

    [DataField]
    public SoundSpecifier? JumpReadySound = new SoundPathSpecifier("/Audio/_BlackM/Vehicles/Helicopter/jump_buzzer.ogg", AudioParams.Default.WithVolume(-4f));

    [DataField]
    public SoundSpecifier? DropSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg", AudioParams.Default.WithVolume(-5f));

    [DataField]
    public SoundSpecifier? DropLandSound = new SoundCollectionSpecifier("MetalSlam", AudioParams.Default.WithVolume(-10f).WithVariation(0.15f));

    [DataField]
    public SoundSpecifier? EmergencySound = new SoundPathSpecifier("/Audio/_BlackM/Vehicles/Helicopter/emergency_alarm.ogg", AudioParams.Default.WithVolume(-2f));

    [DataField]
    public SoundSpecifier? FlightLoopSound;

    [DataField]
    public float FlightLoopVolume = 4f;

    [DataField]
    public float FlightLoopRange = 40f;

    [DataField]
    public SoundSpecifier? CabinLoopSound;

    [DataField]
    public SoundSpecifier? DoorWindSound;

    [DataField]
    public EntProtoId? EngineAction = "ActionBMHelicopterEngine";

    [DataField]
    public EntProtoId? LiftAction = "ActionBMHelicopterLift";

    [DataField]
    public EntProtoId? SpotlightAction = "ActionBMHelicopterSpotlight";

    [DataField]
    public EntProtoId? ExitAction = "ActionBMHelicopterExit";

    [DataField]
    public EntProtoId? AltitudeAction = "ActionBMHelicopterAltitude";

    [DataField]
    public EntProtoId? RocketsAction = "ActionBMHelicopterRockets";

    [ViewVariables]
    public List<EntityUid> PilotActions = new();

    [ViewVariables]
    public HashSet<EntityUid> Viewers = new();

    [ViewVariables]
    public HashSet<ICommonSession> Subscribed = new();

    [ViewVariables]
    public HashSet<EntityUid> Spotters = new();

    [ViewVariables]
    public TimeSpan NextSubscriptionRefresh;

    [ViewVariables]
    public TimeSpan NextShake;

    [DataField]
    public float LurchThreshold = 3.2f;

    [DataField]
    public float LurchKnockdownThreshold = 4.1f;

    [DataField]
    public float LurchKnockdownChance = 0.45f;

    [DataField]
    public TimeSpan LurchKnockdown = TimeSpan.FromSeconds(1.5);

    [DataField]
    public float LurchThrowScale = 0.3f;

    [DataField]
    public float LurchMaxThrow = 0.9f;

    [DataField]
    public TimeSpan LurchCooldown = TimeSpan.FromSeconds(1.2);

    [DataField]
    public float TurbulenceInterval = 4f;

    [DataField]
    public float TurbulenceStrongChance = 0.08f;

    [ViewVariables]
    public Vector2 LastVelocity;

    [ViewVariables]
    public Vector2 SmoothedAccel;

    [ViewVariables]
    public float LastHeading;

    [ViewVariables]
    public float YawRate;

    [ViewVariables]
    public bool HasLastVelocity;

    [ViewVariables]
    public TimeSpan NextLurch;

    [ViewVariables]
    public TimeSpan NextTurbulence;
}

[Serializable, NetSerializable]
public enum BMHelicopterState : byte
{
    Off,
    Starting,
    Idle,
    TakingOff,
    Flying,
    Landing,
    Stopping,
}
