using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.Medical;

[Serializable, NetSerializable]
public enum SurgeryUiKey : byte
{
    Key
}

[Serializable, NetSerializable]
public enum SurgeryStage : byte
{
    Preparation,
    Exposure,
    Unfasten,
    Separate,
    Neutralize,
    Extraction,
    Completed,
    Failed
}

[Serializable, NetSerializable]
public enum SurgeryTool : byte
{
    Scalpel,
    Retractor,
    Drill,
    Saw,
    Cautery,
    Hemostat
}

[Serializable, NetSerializable]
public enum SurgeryAction : byte
{
    Continue
}

[Serializable, NetSerializable]
public sealed class SurgeryUiState(
    NetEntity patient,
    string patientName,
    SurgeryStage stage,
    int revision,
    float pulse,
    int step,
    int totalSteps,
    TimeSpan phaseStart,
    TimeSpan phaseEnd,
    SurgeryTool tool,
    bool busy,
    bool canExecute,
    string status) : BoundUserInterfaceState
{
    public readonly NetEntity Patient = patient;
    public readonly string PatientName = patientName;
    public readonly SurgeryStage Stage = stage;
    public readonly int Revision = revision;
    public readonly float Pulse = pulse;
    public readonly int Step = step;
    public readonly int TotalSteps = totalSteps;
    public readonly TimeSpan PhaseStart = phaseStart;
    public readonly TimeSpan PhaseEnd = phaseEnd;
    public readonly SurgeryTool Tool = tool;
    public readonly bool Busy = busy;
    public readonly bool CanExecute = canExecute;
    public readonly string Status = status;
}

[Serializable, NetSerializable]
public sealed class SurgeryActionMessage(int revision, SurgeryAction action) : BoundUserInterfaceMessage
{
    public readonly int Revision = revision;
    public readonly SurgeryAction Action = action;
}
