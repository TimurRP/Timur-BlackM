using Content.Shared._BlackM.Access;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;

namespace Content.Client._BlackM.Access;

public sealed partial class ClientAccessCardHolderSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<AccessCardHolderComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<AccessCardHolderComponent, EntInsertedIntoContainerMessage>(OnContainerModified);
        SubscribeLocalEvent<AccessCardHolderComponent, EntRemovedFromContainerMessage>(OnContainerModified);
    }

    private void OnStartup(EntityUid uid, AccessCardHolderComponent component, ComponentStartup args)
    {
        UpdateSprite(uid, component);
    }

    private void OnContainerModified(EntityUid uid, AccessCardHolderComponent component, ContainerModifiedMessage args)
    {
        if (args.Container.ID != component.BadgeContainerId)
            return;

        UpdateSprite(uid, component);
    }

    private void UpdateSprite(EntityUid uid, AccessCardHolderComponent component)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        if (!_container.TryGetContainer(uid, component.BadgeContainerId, out var container))
            return;

        var entity = (uid, sprite);
        for (var i = 0; i < component.MaxBadges; i++)
        {
            var layer = _sprites.LayerMapReserve(entity, $"badge_layer_{i}");
            if (i >= container.ContainedEntities.Count
                || !TryComp<BadgeComponent>(container.ContainedEntities[i], out var badge)
                || string.IsNullOrEmpty(badge.CardSpriteState))
            {
                _sprites.LayerSetVisible(entity, layer, false);
                continue;
            }

            _sprites.LayerSetRsiState(entity, layer, badge.CardSpriteState);
            _sprites.LayerSetVisible(entity, layer, true);
        }
    }
}
