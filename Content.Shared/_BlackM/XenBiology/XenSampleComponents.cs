using Content.Shared.DoAfter;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.XenBiology;

[RegisterComponent]
public sealed partial class XenSampleSourceComponent : Component
{
    [DataField]
    public EntProtoId FilledCapsulePrototype = "XenSampleCapsuleGeneric";

    [DataField]
    public TimeSpan SampleDelay = TimeSpan.FromSeconds(4);

    [DataField]
    public TimeSpan SampleCooldown = TimeSpan.FromMinutes(2);

    [DataField]
    public bool RequireDead;

    [DataField]
    public bool SingleUse;

    [DataField]
    public bool SampleTaken;

    [ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan NextSampleTime = TimeSpan.Zero;
}

[RegisterComponent]
public sealed partial class XenSampleExtractorComponent : Component
{
    [DataField]
    public string CapsuleSlotId = "xen_sample_capsule";
}

[RegisterComponent]
public sealed partial class XenSampleCapsuleComponent : Component
{
    [DataField]
    public bool Filled;
}

[RegisterComponent]
public sealed partial class ScientificCrusherInputComponent : Component
{
    [DataField]
    public int Points;

    [DataField]
    public float IncidentChance;

    [DataField(required: true)]
    public ProtoId<StackPrototype> MaterialStack;

    [DataField]
    public int MaterialAmount = 1;

    [DataField]
    public EntProtoId? EmptyResult;
}

[RegisterComponent]
public sealed partial class XenExperimentResultComponent : Component
{
    [ViewVariables(VVAccess.ReadOnly)]
    public ProtoId<XenExperimentPrototype>? Experiment;

    [ViewVariables(VVAccess.ReadOnly)]
    public int RecordedData;

    [ViewVariables(VVAccess.ReadOnly)]
    public int MaterialAmount;

    [ViewVariables(VVAccess.ReadOnly)]
    public XenExperimentResultQuality Quality;
}

[Serializable, NetSerializable]
public enum XenExperimentResultQuality : byte
{
    Analyzed,
    Unstable,
    Spoiled
}

[Serializable, NetSerializable]
public enum XenExperimentResultVisuals : byte
{
    Quality
}

[Serializable, NetSerializable]
public sealed partial class XenSampleExtractDoAfterEvent : DoAfterEvent
{
    [DataField]
    public NetEntity Vial;

    private XenSampleExtractDoAfterEvent()
    {
    }

    public XenSampleExtractDoAfterEvent(NetEntity vial)
    {
        Vial = vial;
    }

    public override DoAfterEvent Clone() => new XenSampleExtractDoAfterEvent(Vial);
}
