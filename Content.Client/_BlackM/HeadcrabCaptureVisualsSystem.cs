using Content.Shared._BlackM.Headcrab;
using Robust.Client.GameObjects;

namespace Content.Client._BlackM.Headcrab;

public sealed partial class HeadcrabCaptureVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;

    private const string Layer = "blackm-attached-headcrab";

    private static readonly PrototypeLayerData Headcrab = new()
    {
        RsiPath = "_BlackM/Mobs/headcrab_helmet.rsi",
        State = "equipped-HELMET",
        Visible = true,
    };

    public override void Initialize()
    {
        SubscribeLocalEvent<HeadcrabCaptureVisualsComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<HeadcrabCaptureVisualsComponent, AppearanceChangeEvent>(OnAppearanceChange);
        SubscribeLocalEvent<HeadcrabCaptureVisualsComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStartup(Entity<HeadcrabCaptureVisualsComponent> ent, ref ComponentStartup args)
    {
        if (TryComp<SpriteComponent>(ent, out var sprite))
            Show((ent.Owner, sprite));
    }

    private void OnAppearanceChange(Entity<HeadcrabCaptureVisualsComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite != null)
            Show((ent.Owner, args.Sprite));
    }

    private void Show(Entity<SpriteComponent> body)
    {
        var index = _sprites.LayerMapReserve(body.AsNullable(), Layer);
        _sprites.LayerSetData(body.AsNullable(), index, Headcrab);
    }

    private void OnShutdown(Entity<HeadcrabCaptureVisualsComponent> ent, ref ComponentShutdown args)
    {
        _sprites.RemoveLayer(ent.Owner, Layer, logMissing: false);
    }
}
