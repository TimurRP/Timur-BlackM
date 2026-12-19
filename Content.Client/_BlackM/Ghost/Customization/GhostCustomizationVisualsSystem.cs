#pragma warning disable CS0618

using Content.Shared._BlackM.Ghost.Customization;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.Ghost.Customization;

public sealed partial class GhostCustomizationVisualsSystem : EntitySystem
{
    private const string SkinLayer = "blackMGhostSkin";

    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GhostCustomizationComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnState(EntityUid uid, GhostCustomizationComponent component, ref AfterAutoHandleStateEvent args)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite) ||
            !_sprites.LayerMapTryGet((uid, sprite), "ghostVariant", out var vanilla, false))
            return;

        var target = (uid, sprite);
        if (string.IsNullOrEmpty(component.SelectedSprite) || component.SelectedSprite == "GhostDefault" ||
            !_proto.TryIndex<GhostSpritePrototype>(component.SelectedSprite, out var proto))
        {
            if (_sprites.LayerMapTryGet(target, SkinLayer, out var previous, false))
            {
                _sprites.LayerSetVisible(target, previous, false);
                _sprites.LayerSetVisible(target, vanilla, true);
            }
            return;
        }

        var skin = _sprites.LayerMapReserve(target, SkinLayer);
        _sprites.LayerSetSprite(target, skin, proto.Sprite);
        sprite.LayerSetShader(skin, "unshaded");
        _sprites.LayerSetColor(target, skin, proto.SpriteColor);
        _sprites.LayerSetScale(target, skin, proto.Scale);
        _sprites.LayerSetVisible(target, skin, true);
        _sprites.LayerSetVisible(target, vanilla, false);
    }
}
