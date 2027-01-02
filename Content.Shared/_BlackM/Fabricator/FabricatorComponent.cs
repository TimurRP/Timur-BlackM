using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.Fabricator;

[RegisterComponent, NetworkedComponent]
public sealed partial class BlackMFabricatorComponent : Component
{
    public const string ResinSlot = "blackm-resin";
    public const string ItemSlot = "blackm-equipment";

    [DataField] public float SensorRange = 2.5f;
    [DataField] public LocId AccessDeniedMessage = "blackm-fabricator-security-only";
    [DataField] public SoundSpecifier? OpenSound;
    [DataField] public SoundSpecifier? CloseSound;
    [DataField] public SoundSpecifier? LoadSound;
    [DataField] public SoundSpecifier? UnloadSound;
    [DataField] public SoundSpecifier? FabricateSound;
    [DataField] public SoundSpecifier? CompleteSound;

    [ViewVariables] public TimeSpan NextMotionSound;
    [ViewVariables] public TimeSpan NextSlotSound;

    [ViewVariables] public TimeSpan NextCheck;
    [ViewVariables] public TimeSpan FinishTime;
    [ViewVariables] public string? Recipe;
    [ViewVariables] public EntityUid? Operator;
    [ViewVariables] public EntityUid? ReservedInput;
    [ViewVariables] public EntityUid? ReservedResin;
    [ViewVariables] public bool Nearby;
}

[Serializable, NetSerializable]
public enum BlackMFabricatorUiKey : byte
{
    Key
}

[Serializable, NetSerializable]
public enum BlackMFabricatorVisuals : byte
{
    Phase
}

[Serializable, NetSerializable]
public enum BlackMFabricatorPhase : byte
{
    Off,
    Sensor,
    Open,
    Building
}

[Serializable, NetSerializable]
public enum BlackMFabricatorAction : byte
{
    Insert,
    ReturnResin,
    ReturnItem,
    Fabricate
}

[Serializable, NetSerializable]
public sealed class BlackMFabricatorMessage(BlackMFabricatorAction action, string? recipe = null) : BoundUserInterfaceMessage
{
    public readonly BlackMFabricatorAction Action = action;
    public readonly string? Recipe = recipe;
}

[Serializable, NetSerializable]
public sealed class BlackMFabricatorState(int resin, string? input, string? recipe, bool canonicalKovak = false) : BoundUserInterfaceState
{
    public readonly int Resin = resin;
    public readonly string? Input = input;
    public readonly string? Recipe = recipe;
    public readonly bool CanonicalKovak = canonicalKovak;
}
