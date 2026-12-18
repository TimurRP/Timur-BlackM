using Content.Shared.Humanoid;
using Robust.Shared.Prototypes;

namespace Content.Shared._BlackM.CivilianClothing;

[Prototype]
public sealed partial class CivilianClothingSetPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = string.Empty;
    [DataField(required: true)] public LocId Name { get; private set; }
    [DataField] public int Priority { get; private set; }
    [DataField] public Dictionary<string, List<EntProtoId>> Equipment { get; set; } = new();
    [DataField] public Dictionary<string, List<EntProtoId>> FemaleEquipment { get; set; } = new();

    public static int StableSeed(string text)
    {
        var value = 2166136261u;
        foreach (var c in text)
            value = unchecked((value ^ c) * 16777619u);
        return unchecked((int) value);
    }

    public EntProtoId? GetGearSeeded(string slot, int seed, Sex sex)
    {
        List<EntProtoId>? options = null;
        if (sex == Sex.Female && FemaleEquipment.TryGetValue(slot, out var female) && female.Count > 0)
            options = female;
        else if (Equipment.TryGetValue(slot, out var standard) && standard.Count > 0)
            options = standard;
        if (options == null)
            return null;
        var hash = unchecked((uint) (StableSeed(slot) ^ seed));
        hash = unchecked((hash ^ (hash >> 16)) * 0x7feb352du);
        hash = unchecked((hash ^ (hash >> 15)) * 0x846ca68bu);
        hash ^= hash >> 16;
        return options[(int) (hash % (uint) options.Count)];
    }
}
