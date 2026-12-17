using Content.Server.Body;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Humanoid.Systems;
using Content.Server.Zombies;
using Content.Shared._BlackM.Zombies;
using Content.Shared.Body;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.SSDIndicator;
using Content.Shared.Zombies;

namespace Content.Server._BlackM.Zombies;

public sealed partial class XenInfectedInitializationSystem : XenEmergenceBlockerSystem
{
    [Dependency] private ZombieSystem _zombies = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<XenInfectedComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<XenInfectedComponent, MapInitEvent>(OnMapInit,
            after: [typeof(InitialBodySystem), typeof(VisualBodySystem), typeof(RandomHumanoidAppearanceSystem)]);
    }

    private void OnStartup(Entity<XenInfectedComponent> ent, ref ComponentStartup args)
    {
        if (HasComp<ZombieComponent>(ent))
            EnsureComp<XenInfectedVisualsComponent>(ent);
    }

    private void OnMapInit(Entity<XenInfectedComponent> ent, ref MapInitEvent args)
    {
        if (!ent.Comp.SpawnInfected || HasComp<ZombieComponent>(ent))
            return;

        _zombies.ZombifyEntity(ent);
        if (!HasComp<ZombieComponent>(ent))
            return;

        StartEmergence(ent);

        RemComp<GhostRoleComponent>(ent);
        RemComp<GhostTakeoverAvailableComponent>(ent);
        RemComp<SSDIndicatorComponent>(ent);
        _hands.RemoveHands(ent.Owner);
        RemComp<HandsComponent>(ent);
    }
}
