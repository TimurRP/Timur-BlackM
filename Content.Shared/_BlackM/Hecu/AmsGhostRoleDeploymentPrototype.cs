using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._BlackM.Hecu;

public enum AmsGhostRoleTrigger : byte
{
    HecuDeployment,
    SyncDelay,
}

[Prototype]
public sealed partial class AmsGhostRoleDeploymentPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public ProtoId<RandomHumanoidSettingsPrototype> Settings;
    [DataField(required: true)] public ProtoId<JobPrototype> Job;
    [DataField(required: true)] public ProtoId<JobPrototype> WhitelistJob;
    [DataField(required: true)] public LocId Name;
    [DataField(required: true)] public LocId Description;
    [DataField(required: true)] public LocId Rules;
    [DataField(required: true)] public List<EntProtoId> MindRoles = new();
    [DataField] public List<ProtoId<JobPrototype>> AdditionalJobBans = new();
    [DataField] public List<ProtoId<AntagPrototype>> Antags = new();
    [DataField(required: true)] public AmsGhostRoleTrigger Trigger;
    [DataField] public bool LaunchFallback;
    [DataField] public float? SyncDelaySeconds;
    [DataField] public int? MaxClaimsPerRound;
    [DataField] public bool RestrictJobToRole;
}
