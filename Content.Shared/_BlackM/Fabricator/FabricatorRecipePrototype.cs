using Robust.Shared.Prototypes;

namespace Content.Shared._BlackM.Fabricator;

[Prototype]
public sealed partial class BlackMFabricatorRecipePrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public int ResinCost;
    [DataField(required: true)] public EntProtoId Output;
    [DataField] public int BuildSeconds = 15;
    [DataField] public bool EmptyFirearm;
    [DataField] public EntProtoId? Input;
    [DataField] public List<EntProtoId> Compatible = new();
    [DataField] public LocId? Name;

    public bool Accepts(string id)
    {
        return Input?.Id == id || Compatible.Contains(new EntProtoId(id));
    }

    public bool CanCraftWith(string? id)
    {
        if (Input is { } required)
            return required.Id == id;

        return id == null || Compatible.Count == 0 || Accepts(id);
    }
}
