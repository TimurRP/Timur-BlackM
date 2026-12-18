using Content.Shared.Decals;
using Robust.Shared.GameStates;

namespace Content.Shared._BlackM.Decals;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, UnsavedComponent]
public sealed partial class BlackMWideDecalsComponent : Component
{
    public const string LogoId = "BlackMBlackMesa10x4White";

    [AutoNetworkedField]
    public Dictionary<DecalIndex, Decal> Decals = new();
}
