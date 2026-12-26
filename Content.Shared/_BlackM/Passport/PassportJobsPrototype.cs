using Robust.Shared.Prototypes;

namespace Content.Shared._BlackM.Passport;

[Prototype]
public sealed partial class PassportJobsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField("jobs")]
    public HashSet<string> Jobs { get; private set; } = new();

    [DataField]
    public EntProtoId Passport { get; private set; } = "PassportBM";

    [DataField]
    public int Priority { get; private set; }
}
