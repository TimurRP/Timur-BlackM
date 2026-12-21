using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._BlackM.VoidFall;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class BlackMVoidFallingComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField, AutoNetworkedField]
    public TimeSpan EndTime;

    [DataField, AutoNetworkedField]
    public TimeSpan Duration = TimeSpan.FromSeconds(1.8);

    [DataField, AutoNetworkedField]
    public TimeSpan HangTime = TimeSpan.FromSeconds(0.32);

    [AutoNetworkedField]
    public bool LooseItem;

    [AutoNetworkedField, ViewVariables]
    public bool BreaksAtImpact;

    public TimeSpan StartTime => EndTime - Duration;
    public float AnimationSeconds => MathF.Max((float) Duration.TotalSeconds, 0.1f);
    public float LipSeconds
    {
        get
        {
            var max = AnimationSeconds * 0.35f;
            return Math.Clamp((float) HangTime.TotalSeconds * 0.51f, MathF.Min(0.05f, max), max);
        }
    }
    public float ContactProgress => LooseItem ? 0.66f : 0.75f;

    [ViewVariables]
    public TimeSpan ImpactAt => StartTime + TimeSpan.FromSeconds(LipSeconds + ContactProgress * (AnimationSeconds - LipSeconds));

    [AutoNetworkedField, ViewVariables]
    public bool Resting;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField, AutoNetworkedField, ViewVariables]
    public TimeSpan? RestingExpiresAt;

    [AutoNetworkedField]
    public bool ImpactDebris;

    [AutoNetworkedField]
    public bool ImpactCue;

    [AutoNetworkedField]
    public Vector2 ImpactOffset;

    public bool Splitting;

    public EntityUid? SourceMap;
    public MapCoordinates RestingLocation;
    public BodyType? PreviousBodyType;
    public bool PreviouslyCollidable;
    public bool RestoreCollisionWake;
    public bool RestoreAllowRevives;
}
