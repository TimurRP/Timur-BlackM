using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._BlackM.Passport;

[Prototype]
public sealed partial class PassportStylePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public ResPath CoverTexture { get; private set; }

    [DataField]
    public LocId? Organization { get; private set; }
}
