using Content.Client.Wires.Visualizers;
using Content.Shared.Doors.Components;
using Content.Shared.SprayPainter.Prototypes;
using Content.Shared.Tools.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Doors;

public sealed partial class BlackMAirlockVisualSystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    private const string BlackMAirlockRoot = "/Textures/_BlackM/Structures/Doors/Airlocks/";
    private static readonly ResPath StandardEffects = new("/Textures/Structures/Doors/Airlocks/Effects/airlock-effects.rsi");

    private static readonly Enum[] EffectLayers =
    [
        DoorVisualLayers.BaseUnlit,
        DoorVisualLayers.BaseBolted,
        DoorVisualLayers.BaseEmergencyAccess,
        DoorVisualLayers.BaseEmagging,
        WeldableLayers.BaseWelded,
        WiresVisualLayers.MaintenancePanel,
    ];

    public override void Initialize()
    {
        base.Initialize();
        EntityManager.EntityInitialized += OnEntityInitialized;
        SubscribeLocalEvent<SpriteComponent, AppearanceChangeEvent>(OnAppearance);
    }

    public override void Shutdown()
    {
        EntityManager.EntityInitialized -= OnEntityInitialized;
        base.Shutdown();
    }

    private void OnEntityInitialized(Entity<MetaDataComponent> ent)
    {
        if (HasComp<AirlockComponent>(ent) &&
            TryComp<SpriteComponent>(ent, out var sprite) &&
            UsesBlackMArt(sprite.BaseRSI))
        {
            SetEffectsHidden((ent.Owner, sprite), true);
        }
    }

    private void OnAppearance(Entity<SpriteComponent> ent, ref AppearanceChangeEvent args)
    {
        if (!HasComp<AirlockComponent>(ent) ||
            !args.TryGetData<string>(PaintableVisuals.Prototype, out var paint) ||
            !_prototypes.Resolve(paint, out var prototype) ||
            !prototype.TryComp(out SpriteComponent? target, _factory) ||
            target.BaseRSI == null)
        {
            return;
        }

        SetEffectsHidden((ent.Owner, ent.Comp), UsesBlackMArt(target.BaseRSI));
    }

    private static bool UsesBlackMArt(RSI? rsi) =>
        rsi != null && rsi.Path.ToString().StartsWith(BlackMAirlockRoot, StringComparison.Ordinal);

    private void SetEffectsHidden(Entity<SpriteComponent?> sprite, bool hidden)
    {
        if (!_sprites.TryGetLayer(sprite, DoorVisualLayers.BaseUnlit, out var unlit, false) ||
            unlit.ActualRsi?.Path != StandardEffects)
        {
            return;
        }

        var alpha = hidden ? 0f : 1f;
        if (unlit.Color.A == alpha)
            return;

        foreach (var key in EffectLayers)
        {
            if (_sprites.TryGetLayer(sprite, key, out var layer, false) && layer.ActualRsi?.Path == StandardEffects)
                _sprites.LayerSetColor(layer, layer.Color.WithAlpha(alpha));
        }
    }
}
