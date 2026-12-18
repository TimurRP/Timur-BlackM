using Content.Shared.Access.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.GameStates;

namespace Content.Shared._BlackM.Access;

/// <summary>Keeps the HEV cabinet's access requirement after its lock has been unlocked.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class LambdaHevStorageComponent : Component;

public sealed partial class LambdaHevStorageSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LambdaHevStorageComponent, OpenableOpenAttemptEvent>(OnOpen);
        SubscribeLocalEvent<LambdaHevStorageComponent, ItemSlotEjectAttemptEvent>(OnEject);
        SubscribeLocalEvent<LambdaHevStorageComponent, ItemSlotInsertAttemptEvent>(OnInsert);
    }

    private void OnOpen(Entity<LambdaHevStorageComponent> ent, ref OpenableOpenAttemptEvent args)
    {
        if (!args.Cancelled && args.User is { } user && !_access.IsAllowed(user, ent))
            args.Cancelled = true;
    }

    private void OnEject(Entity<LambdaHevStorageComponent> ent, ref ItemSlotEjectAttemptEvent args)
    {
        if (!args.Cancelled && args.User is { } user && !_access.IsAllowed(user, ent))
            args.Cancelled = true;
    }

    private void OnInsert(Entity<LambdaHevStorageComponent> ent, ref ItemSlotInsertAttemptEvent args)
    {
        if (!args.Cancelled && args.User is { } user && !_access.IsAllowed(user, ent))
            args.Cancelled = true;
    }
}
