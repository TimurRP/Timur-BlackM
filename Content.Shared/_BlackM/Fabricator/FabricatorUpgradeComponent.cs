using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.Fabricator;

[Flags, Serializable, NetSerializable]
public enum BlackMUpgradeKind : byte
{
    None = 0,
    Stabilizer = 1,
    AutoLoader = 2,
    Kevlar = 4
}

[RegisterComponent, NetworkedComponent]
public sealed partial class BlackMFabricatorUpgradeComponent : Component
{
    [DataField(required: true)] public ProtoId<BlackMFabricatorRecipePrototype> Recipe;
    [DataField(required: true)] public BlackMUpgradeKind Kind;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BlackMInstalledUpgradesComponent : Component
{
    [DataField, AutoNetworkedField] public BlackMUpgradeKind Installed;
    [DataField] public float? OriginalMinRicochet;
    [DataField] public float? OriginalMaxRicochet;
    [DataField] public float? OriginalBallisticStopChance;
}
