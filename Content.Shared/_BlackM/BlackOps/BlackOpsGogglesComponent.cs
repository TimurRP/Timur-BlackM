using Robust.Shared.GameStates;

namespace Content.Shared._BlackM.BlackOps;

[RegisterComponent, NetworkedComponent]
public sealed partial class BlackOpsGogglesComponent : Component
{
    [DataField]
    public float FlashMultiplier = 2f;
}
