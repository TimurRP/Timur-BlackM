using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.Radio;

[RegisterComponent]
public sealed partial class DepartmentRadioComponent : Component
{
    public const int MaxMessageLength = 256;
    public const int MaxCallsignLength = 7;
}

[Serializable, NetSerializable]
public enum DepartmentRadioUiKey : byte
{
    Key
}

[Serializable, NetSerializable]
public sealed class DepartmentRadioPortrait(string? species, bool showFace,
    List<DepartmentRadioPortraitLayer> body, List<DepartmentRadioPortraitEquipment> equipment)
{
    public readonly string? Species = species;
    public readonly bool ShowFace = showFace;
    public readonly List<DepartmentRadioPortraitLayer> Body = body;
    public readonly List<DepartmentRadioPortraitEquipment> Equipment = equipment;
}

[Serializable, NetSerializable]
public sealed record DepartmentRadioPortraitLayer(
    int Order, string? Rsi, string? State, string? Texture, Color Tint, Vector2 Offset, Vector2 Scale, Angle Rotation);

[Serializable, NetSerializable]
public sealed record DepartmentRadioPortraitEquipment(
    int Order, string Slot, string? Prototype, string? Rsi, Vector2 Offset,
    bool Toggled, Color? ToggleColor, List<DepartmentRadioPortraitLayer> Layers);

[Serializable, NetSerializable]
public sealed class DepartmentRadioLine(string channel, string sender, string text, NetEntity? source, DepartmentRadioPortrait? portrait)
{
    public readonly string Channel = channel;
    public readonly string Sender = sender;
    public readonly string Text = text;
    public readonly NetEntity? Source = source;
    public readonly DepartmentRadioPortrait? Portrait = portrait;
}

[Serializable, NetSerializable]
public sealed class DepartmentRadioState(
    List<string> channels,
    List<DepartmentRadioLine> history,
    string callsign,
    Dictionary<string, string> channelKeyPrototypes,
    bool isPinned) : BoundUserInterfaceMessage
{
    public readonly List<string> Channels = channels;
    public readonly List<DepartmentRadioLine> History = history;
    public readonly string Callsign = callsign;
    public readonly Dictionary<string, string> ChannelKeyPrototypes = channelKeyPrototypes;
    public readonly bool IsPinned = isPinned;
}


[Serializable, NetSerializable]
public sealed class DepartmentRadioSetPinnedMessage(bool isPinned) : BoundUserInterfaceMessage
{
    public readonly bool IsPinned = isPinned;
}

[Serializable, NetSerializable]
public sealed class DepartmentRadioSendMessage(string channel, string text) : BoundUserInterfaceMessage
{
    public readonly string Channel = channel;
    public readonly string Text = text;
}

[Serializable, NetSerializable]
public sealed class DepartmentRadioAlertEvent(DepartmentRadioLine line) : EntityEventArgs
{
    public readonly DepartmentRadioLine Line = line;
}
[Serializable, NetSerializable]
public sealed class DepartmentRadioRequestStateMessage : BoundUserInterfaceMessage
{
}

[Serializable, NetSerializable]
public sealed class DepartmentRadioSetCallsignMessage(string callsign) : BoundUserInterfaceMessage
{
    public readonly string Callsign = callsign;
}

[Serializable, NetSerializable]
public enum DepartmentRadioCallsignStatus : byte
{
    Updated,
    Cleared,
    Invalid,
    InUse,
}

[Serializable, NetSerializable]
public sealed class DepartmentRadioCallsignFeedbackMessage(DepartmentRadioCallsignStatus status) : BoundUserInterfaceMessage
{
    public readonly DepartmentRadioCallsignStatus Status = status;
}

[Serializable, NetSerializable]
public sealed class DepartmentRadioTransmitPulseEvent(NetEntity sender) : EntityEventArgs
{
    public readonly NetEntity Sender = sender;
}

[Serializable, NetSerializable]
public sealed class DepartmentRadioInitialStateEvent(NetEntity radio, NetEntity actor, DepartmentRadioState state) : EntityEventArgs
{
    public readonly NetEntity Radio = radio;
    public readonly NetEntity Actor = actor;
    public readonly DepartmentRadioState State = state;
}
