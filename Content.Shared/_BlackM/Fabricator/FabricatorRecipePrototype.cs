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
    [DataField] public EntProtoId? CanonicalInput;
    [DataField] public List<EntProtoId> InputAlternatives = new();
    [DataField] public List<EntProtoId> Compatible = new();
    [DataField] public LocId? Name;

    public EntProtoId? ResolveInput(bool canonicalKovak) => canonicalKovak ? CanonicalInput ?? Input : Input;

    private bool IsInput(string? id, bool canonicalKovak) => id != null &&
        (ResolveInput(canonicalKovak)?.Id == id || InputAlternatives.Contains(new EntProtoId(id)));

    public bool Accepts(string id, bool canonicalKovak = false)
    {
        return IsInput(id, canonicalKovak) || Compatible.Contains(new EntProtoId(id));
    }

    public bool CanCraftWith(string? id, bool canonicalKovak = false)
    {
        if (ResolveInput(canonicalKovak) != null)
            return IsInput(id, canonicalKovak);

        return id == null || Compatible.Count == 0 || Accepts(id, canonicalKovak);
    }
}
