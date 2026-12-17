using Robust.Shared.GameStates;

namespace Content.Shared._BlackM.Armor;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class StaminaBallisticArmorComponent : Component
{
    [DataField, AutoNetworkedField]
    public float StopChance = 0.30f;
}
