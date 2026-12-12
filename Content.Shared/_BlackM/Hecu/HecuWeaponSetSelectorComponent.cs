using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.Hecu;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class HecuWeaponSetSelectorComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public List<ProtoId<HecuWeaponSetPrototype>> Sets = new();
}

[Serializable, NetSerializable]
public enum HecuWeaponSetUiKey : byte
{
    Key
}

[Serializable, NetSerializable]
public sealed class HecuWeaponSetSelectedMessage(ProtoId<HecuWeaponSetPrototype> set) : BoundUserInterfaceMessage
{
    public readonly ProtoId<HecuWeaponSetPrototype> Set = set;
}
