using Content.Shared._BlackM.Hecu;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._BlackM.Hecu;

public sealed partial class HecuWeaponSetSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public override void Initialize()
    {
        Subs.BuiEvents<HecuWeaponSetSelectorComponent>(HecuWeaponSetUiKey.Key, subs =>
        {
            subs.Event<HecuWeaponSetSelectedMessage>(OnSetSelected);
        });
    }

    private void OnSetSelected(Entity<HecuWeaponSetSelectorComponent> ent, ref HecuWeaponSetSelectedMessage args)
    {
        if (TerminatingOrDeleted(ent) ||
            !_hands.IsHolding(args.Actor, ent, out _) ||
            !ent.Comp.Sets.Contains(args.Set) ||
            !_prototypes.TryIndex(args.Set, out var set))
            return;

        var position = _transform.GetMapCoordinates(ent);
        if (position.MapId == MapId.Nullspace)
            return;

        Del(ent);
        foreach (var item in set.Contents)
            Spawn(item, position);
    }
}
