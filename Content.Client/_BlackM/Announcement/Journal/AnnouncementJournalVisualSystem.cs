using System.Numerics;
using Content.Shared._BlackM.Announcement;
using Content.Shared.Throwing;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;

namespace Content.Client._BlackM.Announcement;

public sealed partial class AnnouncementJournalVisualSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    private static readonly Vector2 InventoryScale = new(0.83f);
    private static readonly Vector2 GroundScale = new(0.70f);

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var journals = EntityQueryEnumerator<AnnouncementJournalComponent, SpriteComponent, TransformComponent>();
        while (journals.MoveNext(out var uid, out _, out var sprite, out var transform))
        {
            if (!_sprites.TryGetLayer((uid, sprite), 0, out var layer, false))
                continue;

            var onGround = transform.MapID != MapId.Nullspace &&
                !_containers.IsEntityInContainer(uid) &&
                !HasComp<ThrownItemComponent>(uid);
            _sprites.LayerSetScale(layer, onGround ? GroundScale : InventoryScale);
        }
    }
}
