using Robust.Shared.GameStates;

namespace Content.Shared._BlackM.ShiftHud;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ShiftLocationComponent : Component
{
    [AutoNetworkedField]
    public string Location = string.Empty;

    public override bool SendOnlyToOwner => true;
}
