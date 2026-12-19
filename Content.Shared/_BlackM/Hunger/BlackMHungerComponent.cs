using Robust.Shared.GameStates;

namespace Content.Shared._BlackM.Hunger;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class BlackMHungerComponent : Component
{
    [AutoNetworkedField, ViewVariables]
    public byte DarknessLevel;
}
