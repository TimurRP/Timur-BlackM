using System.Linq;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._BlackM.Headcrab;
using Content.Shared._BlackM.Houndeye;
using Content.Shared._BlackM.Vortigaunt;
using Content.Shared.Doors;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Prying.Components;
using Robust.Shared.Player;

namespace Content.Server._BlackM.Underground;

[RegisterComponent]
public sealed partial class UndergroundExpeditionMapComponent : Component;

[RegisterComponent]
public sealed partial class UndergroundElevatorDoorComponent : Component;

[RegisterComponent]
public sealed partial class UndergroundXenGhostRoleComponent : Component
{
    public bool Suspended;
}

[ByRefEvent]
public struct UndergroundGhostRoleRegistrationAttemptEvent
{
    public bool Cancelled;
}

public sealed partial class UndergroundXenRestrictionsSystem : EntitySystem
{
    private const string XenFaction = "BlackMXen";

    [Dependency] private GhostRoleSystem _ghostRoles = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private IComponentFactory _componentFactory = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<NpcFactionMemberComponent, MapInitEvent>(OnXenMapInit);
        SubscribeLocalEvent<NpcFactionMemberComponent, UndergroundGhostRoleRegistrationAttemptEvent>(OnRegistrationAttempt);
        SubscribeLocalEvent<UndergroundXenGhostRoleComponent, MapUidChangedEvent>(OnXenMapChanged);
        SubscribeLocalEvent<UndergroundElevatorDoorComponent, BeforeDoorOpenedEvent>(OnDoorOpen);
        SubscribeLocalEvent<UndergroundElevatorDoorComponent, BeforePryEvent>(OnDoorPry);
    }

    internal bool IsRestrictedXen(EntityUid uid, NpcFactionMemberComponent? faction = null)
    {
        return IsExpeditionMap(Transform(uid).MapUid) && _factions.IsMember((uid, faction), XenFaction);
    }

    private bool IsExpeditionMap(EntityUid? uid)
    {
        return uid is { } map && HasComp<UndergroundExpeditionMapComponent>(map);
    }

    private UndergroundXenGhostRoleComponent TrackGhostRole(EntityUid uid)
    {
        var tracked = EnsureComp<UndergroundXenGhostRoleComponent>(uid);
        _meta.AddFlag(uid, MetaDataFlags.ExtraTransformEvents);
        return tracked;
    }

    private void OnRegistrationAttempt(Entity<NpcFactionMemberComponent> ent, ref UndergroundGhostRoleRegistrationAttemptEvent args)
    {
        if (!IsRestrictedXen(ent.Owner, ent.Comp))
            return;

        TrackGhostRole(ent.Owner).Suspended = true;
        args.Cancelled = true;
    }

    private void OnXenMapInit(Entity<NpcFactionMemberComponent> ent, ref MapInitEvent args)
    {
        if (!_factions.IsMember((ent.Owner, ent.Comp), XenFaction) ||
            !TryComp<GhostRoleComponent>(ent.Owner, out var role) ||
            !HasComp<GhostTakeoverAvailableComponent>(ent.Owner))
            return;

        var tracked = TrackGhostRole(ent.Owner);
        if (IsExpeditionMap(Transform(ent.Owner).MapUid))
            SuspendRole(ent.Owner, role, tracked);
    }

    private void OnXenMapChanged(Entity<UndergroundXenGhostRoleComponent> ent, ref MapUidChangedEvent args)
    {
        if (TerminatingOrDeleted(ent) ||
            !TryComp<GhostRoleComponent>(ent.Owner, out var role) ||
            !HasComp<GhostTakeoverAvailableComponent>(ent.Owner))
            return;

        if (IsExpeditionMap(args.NewMap) && _factions.IsMember(ent.Owner, XenFaction))
        {
            SuspendRole(ent.Owner, role, ent.Comp);
            return;
        }

        if (args.NewMap == null || !ent.Comp.Suspended)
            return;

        ent.Comp.Suspended = false;
        if (role.Taken || !_mobState.IsAlive(ent.Owner) || HasComp<ActorComponent>(ent.Owner) ||
            (TryComp<MindContainerComponent>(ent.Owner, out var mind) && mind.HasMind) ||
            MetaData(ent).EntityPrototype is not { } prototype ||
            !prototype.TryComp<GhostRoleComponent>(out _, _componentFactory))
        {
            return;
        }

        _ghostRoles.RegisterGhostRole((ent.Owner, role));
    }

    private void SuspendRole(EntityUid uid, GhostRoleComponent role, UndergroundXenGhostRoleComponent tracked)
    {
        if (_ghostRoles.GhostRoles.Contains((uid, role)))
            tracked.Suspended = true;

        _ghostRoles.UnregisterGhostRole((uid, role));
    }

    private void OnDoorOpen(Entity<UndergroundElevatorDoorComponent> ent, ref BeforeDoorOpenedEvent args)
    {
        if (args.User is { } user && IsXenDoorBlocker(user))
            args.Cancel();
    }

    private void OnDoorPry(Entity<UndergroundElevatorDoorComponent> ent, ref BeforePryEvent args)
    {
        if (IsXenDoorBlocker(args.User))
            args.Cancelled = true;
    }

    private bool IsXenDoorBlocker(EntityUid user)
    {
        return HasComp<HeadcrabComponent>(user) ||
               HasComp<HoundeyeComponent>(user) ||
               HasComp<VortigauntComponent>(user);
    }
}
