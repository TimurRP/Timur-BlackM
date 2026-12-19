namespace Content.Shared.Damage.Components;

public sealed partial class StaminaComponent
{
    [DataField, AutoNetworkedField]
    internal bool SprintFatigueOnly;
}
