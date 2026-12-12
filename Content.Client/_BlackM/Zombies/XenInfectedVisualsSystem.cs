using Content.Shared._BlackM.Zombies;
using Robust.Client.GameObjects;

namespace Content.Client._BlackM.Zombies;

public sealed partial class XenInfectedVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;

    private const string InfectionLayer = "xen_infection_overlay";
    private const string PulseLayer = "xen_infection_animated_overlay";

    private static readonly PrototypeLayerData Infection = new()
    {
        RsiPath = "_BlackM/Mobs/xen_infected_overlay.rsi",
        State = "infected",
        Visible = true,
    };

    private static readonly PrototypeLayerData Pulse = new()
    {
        RsiPath = "Structures/Specific/Anomalies/inner_anom_layer.rsi",
        State = "flesh",
        Shader = "unshaded",
        Visible = true,
    };

    public override void Initialize()
    {
        SubscribeLocalEvent<XenInfectedVisualsComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<XenInfectedVisualsComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStartup(Entity<XenInfectedVisualsComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var target = (ent.Owner, sprite);
        var infection = _sprites.LayerMapReserve(target, InfectionLayer);
        _sprites.LayerSetData(target, infection, Infection);
        var pulse = _sprites.LayerMapReserve(target, PulseLayer);
        _sprites.LayerSetData(target, pulse, Pulse);
    }

    private void OnShutdown(Entity<XenInfectedVisualsComponent> ent, ref ComponentShutdown args)
    {
        _sprites.RemoveLayer(ent.Owner, PulseLayer, logMissing: false);
        _sprites.RemoveLayer(ent.Owner, InfectionLayer, logMissing: false);
    }
}
