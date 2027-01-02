using Content.Shared.VendingMachines;
using Content.Shared.VendingMachines.Components;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._BlackM.Kovak;

[RegisterComponent, NetworkedComponent, UnsavedComponent]
public sealed partial class KovakCanonicalDrobeComponent : Component;

public sealed partial class KovakCanonicalDrobeSystem : EntitySystem
{
    public static readonly ProtoId<VendingMachineInventoryPrototype> Inventory = "KovakCanonicalDrobeInventory";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<KovakCanonicalDrobeComponent, ComponentStartup>(OnStartup);
    }

    private void OnStartup(EntityUid uid, KovakCanonicalDrobeComponent comp, ComponentStartup args)
    {
        if (TryComp<VendingMachineComponent>(uid, out var machine))
            machine.PackPrototypeId = Inventory;
    }
}
