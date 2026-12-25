namespace Content.Server._BlackM.Events.Lighting;

[RegisterComponent, Access(typeof(EmergencyLightingRuleSystem))]
public sealed partial class EmergencyLightingRuleComponent : Component
{
    [ViewVariables]
    public EntityUid? Station;

    [ViewVariables]
    public HashSet<EntityUid> Fixtures = new();

    public TimeSpan NextRefresh;
}
