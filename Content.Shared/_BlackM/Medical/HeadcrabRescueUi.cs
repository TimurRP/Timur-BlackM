using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.Medical;

[Serializable, NetSerializable]
public enum HeadcrabRescuePhase : byte
{
    PendingAttached,
    PendingDead,
    PendingRevive,
    Lost,
    Declined,
    Rescued
}

[Serializable, NetSerializable]
public sealed class HeadcrabRescueEuiState(HeadcrabRescuePhase phase, string? reason = null) : EuiStateBase
{
    public readonly HeadcrabRescuePhase Phase = phase;
    public readonly string? Reason = reason;
}

[Serializable, NetSerializable]
public sealed class HeadcrabRescueDeclineMessage : EuiMessageBase;
