using Content.Shared._BlackM.CivilianClothing;
using Robust.Shared.Prototypes;

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    [DataField]
    public ProtoId<CivilianClothingSetPrototype>? CivilianClothing { get; private set; } = "CivilianClothingCasual";

    [DataField]
    public int CivilianClothingSeed { get; private set; }

    public void SetCivilianClothing(ProtoId<CivilianClothingSetPrototype>? id, int seed)
    {
        CivilianClothing = id;
        CivilianClothingSeed = seed;
    }

    public HumanoidCharacterProfile WithCivilianClothing(ProtoId<CivilianClothingSetPrototype>? id, int seed)
    {
        var copy = new HumanoidCharacterProfile(this);
        copy.SetCivilianClothing(id, seed);
        return copy;
    }

    private void ValidateCivilianClothing(IPrototypeManager prototypes)
    {
        if (CivilianClothing is { } selected && !prototypes.HasIndex(selected))
            SetCivilianClothing(null, 0);
    }
}
