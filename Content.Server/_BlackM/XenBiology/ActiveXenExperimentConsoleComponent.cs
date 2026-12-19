using Content.Shared._BlackM.XenBiology;

namespace Content.Server._BlackM.XenBiology;

[RegisterComponent, Access(typeof(XenExperimentConsoleSystem))]
public sealed partial class ActiveXenExperimentConsoleComponent : Component
{
    public float UiUpdateAccumulator;

    public float IncidentChance;

    public XenExperimentIntervention Intervention;
}
