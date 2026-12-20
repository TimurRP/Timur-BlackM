using System.Numerics;
using Content.Shared._BlackM.Radio;
using Content.Shared.Throwing;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;

namespace Content.Client._BlackM.Radio;

public sealed partial class DepartmentRadioGroundVisualSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    private static readonly Vector2 GroundScale = new(0.70f);

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var radios = EntityQueryEnumerator<DepartmentRadioComponent, SpriteComponent, TransformComponent>();
        while (radios.MoveNext(out var uid, out _, out var sprite, out var transform))
        {
            if (!_sprites.TryGetLayer((uid, sprite), 0, out var layer, false))
                continue;

            var onGround = transform.MapID != MapId.Nullspace &&
                !_containers.IsEntityInContainer(uid) &&
                !HasComp<ThrownItemComponent>(uid);

            _sprites.LayerSetScale(layer, onGround ? GroundScale : Vector2.One);
        }
    }
}
