using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.Medical;

[Serializable, NetSerializable]
public sealed partial class SurgeryPreparationDoAfterEvent : DoAfterEvent
{
    public readonly int Revision;

    public SurgeryPreparationDoAfterEvent(int revision)
    {
        Revision = revision;
    }
    public override DoAfterEvent Clone() => new SurgeryPreparationDoAfterEvent(Revision);
}
