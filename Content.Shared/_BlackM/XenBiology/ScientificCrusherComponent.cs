using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._BlackM.XenBiology;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ScientificCrusherComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Crushing;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan CrushEndTime;

    [DataField, AutoNetworkedField]
    public TimeSpan CrushDuration = TimeSpan.FromSeconds(8);

    [DataField]
    public SoundSpecifier? CycleSound;

    [DataField]
    public SoundSpecifier? ReleaseSound;

    public EntityUid? CycleAudioStream;

    [DataField]
    public EntProtoId IncidentEffect = "EffectSparks";

    [DataField]
    public EntProtoId IncidentRadiationEffect = "XenExperimentRadiationPulse";

    [DataField]
    public float IncidentShockRadius = 3f;

    [DataField]
    public int IncidentShockDamage = 25;

    [DataField]
    public TimeSpan IncidentShockTime = TimeSpan.FromSeconds(4);

    [DataField]
    public DamageSpecifier IncidentDamage = new();
}

[Serializable, NetSerializable]
public enum ScientificCrusherVisuals : byte
{
    Crushing
}
