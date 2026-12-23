using System.Numerics;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._BlackM.BlackOps;

[Prototype]
public sealed partial class PhaseFeedbackPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public SoundSpecifier PlantSound = default!;
    [DataField(required: true)] public SoundSpecifier AvoidSound = default!;
    [DataField(required: true)] public float MinMotionSpeed;
    [DataField(required: true)] public float MotionBreakDistance;
    [DataField(required: true)] public float StartShakeStrength;
    [DataField(required: true)] public float StartShakeDuration;
    [DataField(required: true)] public float StopShakeStrength;
    [DataField(required: true)] public float StopShakeDuration;
    [DataField(required: true)] public float AvoidShakeStrength;
    [DataField(required: true)] public float AvoidShakeDuration;
    [DataField(required: true)] public float ShakeFrequency;
}

[Prototype]
public sealed partial class PhaseMotionStylePrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public int DodgeCopies;
    [DataField(required: true)] public float DodgeGhostAlpha;
    [DataField(required: true)] public float DodgeGhostSpread;
    [DataField(required: true)] public float DodgeFollowTime;
    [DataField(required: true)] public float DodgeJitterDistance;
    [DataField(required: true)] public float DodgeJitterHz;
    [DataField(required: true)] public float DodgeRefresh;
    [DataField(required: true)] public float DodgeStep;
    [DataField(required: true)] public float DodgeStepIn;
    [DataField(required: true)] public float DodgeStepOut;
    [DataField(required: true)] public float AvoidShift;
    [DataField(required: true)] public float AvoidLean;
    [DataField(required: true)] public float AvoidAttack;
    [DataField(required: true)] public float AvoidRecovery;
    [DataField(required: true)] public float AvoidCopyLife;
    [DataField(required: true)] public float StartTime;
    [DataField(required: true)] public Vector2 StartScale;
    [DataField(required: true)] public float StartDrop;
    [DataField(required: true)] public float FlightStretch;
    [DataField(required: true)] public float FlightSqueeze;
    [DataField(required: true)] public float SpeedForFullStretch;
    [DataField(required: true)] public float PoseResponse;
    [DataField(required: true)] public float StopTime;
    [DataField(required: true)] public float StopSlide;
    [DataField(required: true)] public float PullTime;
    [DataField(required: true)] public int EchoCount;
    [DataField(required: true)] public float EchoLifetime;
    [DataField(required: true)] public float EchoMinDistance;
    [DataField(required: true)] public float EchoBreakDistance;
    [DataField(required: true)] public float EchoFadeExponent;
    [DataField(required: true)] public int EchoDepthOffset;
    [DataField(required: true)] public float DiffuseFrom;
    [DataField(required: true)] public EntProtoId PixelEffect;
    [DataField(required: true)] public Color TraceColor;
    [DataField(required: true)] public float TraceWidth;
    [DataField(required: true)] public float TraceLength;
    [DataField(required: true)] public float TraceClearance;
    [DataField(required: true)] public float TraceTime;
}
