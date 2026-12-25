using Content.Server._BlackM.Ams;
using Content.Server._BlackM.DiscordAuth;
using Content.Server.Administration.Managers;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Events;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Humanoid.Systems;
using Content.Server.Players.JobWhitelist;
using Content.Shared._BlackM.Ams;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Players;
using Content.Shared.Roles;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._BlackM.Hecu;

[RegisterComponent]
public sealed partial class HecuGhostRoleSpawnerComponent : Component
{
    [DataField] public ProtoId<RandomHumanoidSettingsPrototype> Settings = "HECUUnlimitedSoldierSettings";
    [ViewVariables] public bool Activated;
}

public sealed partial class HecuGhostRoleSystem : EntitySystem
{
    private static readonly ProtoId<JobPrototype> HecuJob = "HECU";
    private static readonly ProtoId<AntagPrototype> HecuAntag = "HECU";

    [Dependency] private JobWhitelistManager _whitelist = default!;
    [Dependency] private GhostRoleSystem _ghostRoles = default!;
    [Dependency] private RandomHumanoidSystem _humanoids = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private IBanManager _ban = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private DiscordAuthManager _discord = default!;
    [Dependency] private ServerGameTicker _ticker = default!;

    private bool _roundActivated;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => ResetActivation());
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
        SubscribeLocalEvent<AmsHecuDeployedEvent>(OnHecuDeployed);
        SubscribeLocalEvent<AmsLaunchedEvent>(OnAmsLaunched);
        SubscribeLocalEvent<HecuGhostRoleSpawnerComponent, MapInitEvent>(OnMarkerMapInit);
        SubscribeLocalEvent<HecuGhostRoleSpawnerComponent, TakeGhostRoleEvent>(OnTakeRole);
        _whitelist.WhitelistUpdated += OnWhitelistUpdated;
    }

    public override void Shutdown()
    {
        _whitelist.WhitelistUpdated -= OnWhitelistUpdated;
        base.Shutdown();
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent args)
    {
        if (args.New != GameRunLevel.InRound)
            ResetActivation();
    }

    private void ResetActivation()
    {
        if (!_roundActivated)
            return;

        _roundActivated = false;
        var markers = EntityManager.AllEntityQueryEnumerator<HecuGhostRoleSpawnerComponent>();
        while (markers.MoveNext(out var uid, out var marker))
        {
            marker.Activated = false;
            if (!TerminatingOrDeleted(uid))
                RemComp<GhostRoleComponent>(uid);
        }

        _ghostRoles.UpdateAllEui();
    }

    private void OnHecuDeployed(AmsHecuDeployedEvent args)
    {
        if (!TryComp<AmsComponent>(args.Ams, out var ams) || ams.Status != AmsStatus.Synchronizing ||
            !ams.HecuSpawned || ams.SyncStartTime == null)
            return;

        ActivateRound();
    }

    private void OnAmsLaunched(AmsLaunchedEvent args)
    {
        if (_roundActivated || _ticker.RunLevel != GameRunLevel.InRound)
            return;

        var machines = EntityQueryEnumerator<AmsComponent>();
        var launched = false;
        while (machines.MoveNext(out _, out var ams))
        {
            if (ams.Status == AmsStatus.Active && ams.Launched)
            {
                launched = true;
                break;
            }
        }

        if (!launched)
            return;

        ActivateRound();
    }

    private void ActivateRound()
    {
        if (_roundActivated || _ticker.RunLevel != GameRunLevel.InRound)
            return;

        _roundActivated = true;
        var activated = 0;
        var markers = EntityManager.AllEntityQueryEnumerator<HecuGhostRoleSpawnerComponent>();
        while (markers.MoveNext(out var uid, out _))
        {
            if (Activate(uid))
                activated++;
        }

        Log.Info($"HECU unlimited ghost role deployment activated {activated} marker(s).");
    }

    private void OnMarkerMapInit(Entity<HecuGhostRoleSpawnerComponent> ent, ref MapInitEvent args)
    {
        Activate(ent.Owner);
    }

    private bool Activate(EntityUid uid)
    {
        if (!_roundActivated || _ticker.RunLevel != GameRunLevel.InRound || TerminatingOrDeleted(uid) || !TryComp<HecuGhostRoleSpawnerComponent>(uid, out var marker) || marker.Activated)
            return false;

        marker.Activated = true;
        var role = EnsureComp<GhostRoleComponent>(uid);
        role.RoleName = "ghost-role-name-hecu-unlimited";
        role.RoleDescription = "ghost-role-description-hecu-unlimited";
        role.RoleRules = "ghost-role-rules-hecu-unlimited";
        role.MindRoles = ["MindRoleGhostRoleTeamAntagonist"];
        role.JobProto = HecuJob;
        role.RaffleConfig = null;
        _ghostRoles.UpdateAllEui();
        return true;
    }

    public bool IsAvailableTo(EntityUid uid, ICommonSession? player)
    {
        return _roundActivated && _ticker.RunLevel == GameRunLevel.InRound && TryComp<HecuGhostRoleSpawnerComponent>(uid, out var marker) && marker.Activated &&
               !TerminatingOrDeleted(uid) && HasWhitelist(player);
    }

    private bool HasWhitelist(ICommonSession? player)
    {
        return player != null && player.Status == SessionStatus.InGame && player.UserId.UserId != Guid.Empty && player.ContentData() != null &&
               _whitelist.IsWhitelisted(player.UserId, HecuJob);
    }

    private void OnWhitelistUpdated(ICommonSession player)
    {
        if (_roundActivated)
            _ghostRoles.UpdateAllEui();
    }

    private void OnTakeRole(Entity<HecuGhostRoleSpawnerComponent> ent, ref TakeGhostRoleEvent args)
    {
        var player = args.Player;
        if (args.TookRole || !IsAvailableTo(ent.Owner, player) || !TryComp<GhostRoleComponent>(ent, out var role) ||
            role.Taken || MetaData(ent).EntityPaused || player.Status != SessionStatus.InGame ||
            !_players.TryGetSessionById(player.UserId, out var connected) || connected != player ||
            player.AttachedEntity is not { Valid: true } observer || TerminatingOrDeleted(observer) ||
            !HasComp<GhostComponent>(observer) || !TryComp<ActorComponent>(observer, out var actor) || actor.PlayerSession != player ||
            !_discord.CanJoinRound(player.UserId) || _ban.IsRoleBanned(player, new List<ProtoId<JobPrototype>> { HecuJob }) ||
            _ban.IsRoleBanned(player, new List<ProtoId<AntagPrototype>> { HecuAntag }) ||
            !_transform.TryGetMapOrGridCoordinates(ent.Owner, out var coords) ||
            !ProtoMan.TryIndex(ent.Comp.Settings, out _))
            return;

        var allowed = new IsRoleAllowedEvent(player, [HecuJob], [HecuAntag]);
        RaiseLocalEvent(ref allowed);
        if (allowed.Cancelled)
            return;

        var mob = _humanoids.SpawnRandomHumanoid(ent.Comp.Settings.Id, coords.Value, Loc.GetString("ghost-role-name-hecu-unlimited"));
        if (role.MakeSentient)
            _mind.MakeSentient(mob, role.AllowMovement, role.AllowSpeech);

        EnsureComp<MindContainerComponent>(mob);
        _ghostRoles.GhostRoleInternalCreateMindAndTransfer(player, ent.Owner, mob, role);
        if (!_mind.TryGetMind(player.UserId, out var mindId, out var mind) || mind.OwnedEntity != mob)
        {
            QueueDel(mob);
            return;
        }

        _roles.MindAddJobRole(mindId.Value, mind, silent: false, jobPrototype: HecuJob.Id);
        args.TookRole = true;
    }
}
