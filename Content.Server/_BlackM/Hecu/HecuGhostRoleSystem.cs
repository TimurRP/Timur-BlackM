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
using Content.Shared._BlackM.Hecu;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Players;
using Content.Shared.Roles;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.Hecu;

[RegisterComponent]
public sealed partial class HecuGhostRoleSpawnerComponent : Component
{
    [DataField(required: true)] public ProtoId<AmsGhostRoleDeploymentPrototype> Role;
    [ViewVariables] public bool Activated;
}

public sealed partial class HecuGhostRoleSystem : EntitySystem
{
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
    [Dependency] private IGameTiming _timing = default!;

    private readonly Dictionary<string, int> _claims = new();
    private readonly HashSet<string> _claiming = new();
    private bool _hecuDeployed;
    private bool _amsLaunched;
    private EntityUid? _syncAms;
    private TimeSpan? _syncStart;
    private double _syncElapsedSeconds = -1;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => ResetActivation());
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
        SubscribeLocalEvent<AmsHecuDeployedEvent>(OnHecuDeployed);
        SubscribeLocalEvent<AmsLaunchedEvent>(OnAmsLaunched);
        SubscribeLocalEvent<AmsSyncStartedEvent>(OnAmsSyncStarted);
        SubscribeLocalEvent<IsRoleAllowedEvent>(OnIsRoleAllowed);
        SubscribeLocalEvent<HecuGhostRoleSpawnerComponent, MapInitEvent>(OnMarkerMapInit);
        SubscribeLocalEvent<HecuGhostRoleSpawnerComponent, TakeGhostRoleEvent>(OnTakeRole);
        _whitelist.WhitelistUpdated += OnWhitelistUpdated;
    }

    public override void Shutdown()
    {
        _whitelist.WhitelistUpdated -= OnWhitelistUpdated;
        base.Shutdown();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_ticker.RunLevel != GameRunLevel.InRound || _syncAms is not { } uid || _syncStart is not { } start)
            return;

        if (TerminatingOrDeleted(uid) || !TryComp<AmsComponent>(uid, out var ams) || ams.SyncStartTime != start ||
            ams.Status is not (AmsStatus.Synchronizing or AmsStatus.Ready or AmsStatus.Active))
        {
            _syncAms = null;
            return;
        }

        var elapsed = (_timing.CurTime - start).TotalSeconds;
        if (elapsed <= _syncElapsedSeconds)
            return;

        _syncElapsedSeconds = elapsed;
        ActivateMarkers();
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent args)
    {
        if (args.New != GameRunLevel.InRound)
            ResetActivation();
    }

    private void ResetActivation()
    {
        _hecuDeployed = false;
        _amsLaunched = false;
        _syncAms = null;
        _syncStart = null;
        _syncElapsedSeconds = -1;
        _claims.Clear();
        _claiming.Clear();

        var markers = AllEntityQuery<HecuGhostRoleSpawnerComponent>();
        while (markers.MoveNext(out var uid, out var marker))
        {
            marker.Activated = false;
            if (!TerminatingOrDeleted(uid))
                RemComp<GhostRoleComponent>(uid);
        }

        _ghostRoles.UpdateAllEui();
    }

    private void OnAmsSyncStarted(AmsSyncStartedEvent args)
    {
        if (_ticker.RunLevel != GameRunLevel.InRound || _syncStart != null ||
            !TryComp<AmsComponent>(args.Ams, out var ams) || ams.Status != AmsStatus.Synchronizing ||
            ams.SyncStartTime is not { } start)
            return;

        _syncAms = args.Ams;
        _syncStart = start;
        _syncElapsedSeconds = 0;
        ActivateMarkers();
    }

    private void OnHecuDeployed(AmsHecuDeployedEvent args)
    {
        if (_ticker.RunLevel != GameRunLevel.InRound || _hecuDeployed ||
            !TryComp<AmsComponent>(args.Ams, out var ams) || ams.Status != AmsStatus.Synchronizing ||
            !ams.HecuSpawned || ams.SyncStartTime == null)
            return;

        _hecuDeployed = true;
        ActivateMarkers();
    }

    private void OnAmsLaunched(AmsLaunchedEvent args)
    {
        if (_ticker.RunLevel != GameRunLevel.InRound || _amsLaunched)
            return;

        var machines = EntityQueryEnumerator<AmsComponent>();
        while (machines.MoveNext(out _, out var ams))
        {
            if (ams.Status != AmsStatus.Active || !ams.Launched)
                continue;

            _amsLaunched = true;
            ActivateMarkers();
            return;
        }
    }

    private bool IsDeploymentReady(AmsGhostRoleDeploymentPrototype deployment)
    {
        if (_ticker.RunLevel != GameRunLevel.InRound)
            return false;

        return deployment.Trigger switch
        {
            AmsGhostRoleTrigger.HecuDeployment => _hecuDeployed || deployment.LaunchFallback && _amsLaunched,
            AmsGhostRoleTrigger.SyncDelay => deployment.SyncDelaySeconds is { } delay &&
                float.IsFinite(delay) && delay >= 0 && _syncElapsedSeconds >= delay,
            _ => false,
        };
    }

    private bool HasRemainingClaims(AmsGhostRoleDeploymentPrototype deployment)
    {
        return deployment.MaxClaimsPerRound is not { } maximum ||
               _claims.GetValueOrDefault(deployment.ID) < maximum;
    }

    private void ActivateMarkers()
    {
        var markers = AllEntityQuery<HecuGhostRoleSpawnerComponent>();
        while (markers.MoveNext(out var uid, out var marker))
        {
            Activate(uid, marker);
        }
    }

    private void OnMarkerMapInit(Entity<HecuGhostRoleSpawnerComponent> ent, ref MapInitEvent args)
    {
        Activate(ent.Owner, ent.Comp);
    }

    private void Activate(EntityUid uid, HecuGhostRoleSpawnerComponent marker)
    {
        if (marker.Activated || TerminatingOrDeleted(uid) ||
            !ProtoMan.TryIndex(marker.Role, out var deployment) || !IsDeploymentReady(deployment) ||
            !HasRemainingClaims(deployment))
            return;

        var role = EnsureComp<GhostRoleComponent>(uid);
        role.RoleName = deployment.Name;
        role.RoleDescription = deployment.Description;
        role.RoleRules = deployment.Rules;
        role.MindRoles = new List<EntProtoId>(deployment.MindRoles);
        role.JobProto = deployment.Job;
        role.RaffleConfig = null;
        marker.Activated = true;
        _ghostRoles.UpdateAllEui();
        Log.Info($"AMS ghost role deployment '{deployment.ID}' activated at {ToPrettyString(uid)}.");
    }

    public bool IsVisible(EntityUid uid)
    {
        return _ticker.RunLevel == GameRunLevel.InRound && !TerminatingOrDeleted(uid) &&
               TryComp<HecuGhostRoleSpawnerComponent>(uid, out var marker) && marker.Activated &&
               !MetaData(uid).EntityPaused && ProtoMan.TryIndex(marker.Role, out var deployment) &&
               HasRemainingClaims(deployment);
    }

    public string? GetDenialReason(EntityUid uid, ICommonSession? player)
    {
        if (!TryComp<HecuGhostRoleSpawnerComponent>(uid, out var marker) ||
            !ProtoMan.TryIndex(marker.Role, out var deployment))
            return null;

        if (!HasWhitelist(player, deployment.WhitelistJob))
            return "role-not-whitelisted";

        if (player is not null && IsBanned(player, deployment))
            return "role-ban";

        return null;
    }

    public bool IsAvailableTo(EntityUid uid, ICommonSession? player)
    {
        return IsVisible(uid) && TryComp<HecuGhostRoleSpawnerComponent>(uid, out var marker) &&
               ProtoMan.TryIndex(marker.Role, out var deployment) && !_claiming.Contains(deployment.ID) &&
               GetDenialReason(uid, player) == null;
    }

    private bool HasWhitelist(ICommonSession? player, ProtoId<JobPrototype> job)
    {
        return player != null && player.Status == SessionStatus.InGame && player.UserId.UserId != Guid.Empty && player.ContentData() != null &&
               _whitelist.IsWhitelisted(player.UserId, job);
    }

    private bool IsBanned(ICommonSession player, AmsGhostRoleDeploymentPrototype deployment)
    {
        var jobs = new List<ProtoId<JobPrototype>>(deployment.AdditionalJobBans) { deployment.Job };
        return _ban.IsRoleBanned(player, jobs) || _ban.IsRoleBanned(player, deployment.Antags);
    }

    private void OnWhitelistUpdated(ICommonSession player)
    {
        if (_hecuDeployed || _amsLaunched || _syncStart != null)
            _ghostRoles.UpdateAllEui();
    }

    private bool HasActiveMarker(AmsGhostRoleDeploymentPrototype deployment)
    {
        var markers = AllEntityQuery<HecuGhostRoleSpawnerComponent>();
        while (markers.MoveNext(out var uid, out var marker))
        {
            if (marker.Role.Id == deployment.ID && IsVisible(uid))
                return true;
        }

        return false;
    }

    private void OnIsRoleAllowed(ref IsRoleAllowedEvent ev)
    {
        if (ev.Jobs == null)
            return;

        foreach (var deployment in ProtoMan.EnumeratePrototypes<AmsGhostRoleDeploymentPrototype>())
        {
            if (!deployment.RestrictJobToRole || !ev.Jobs.Contains(deployment.Job))
                continue;

            if (!IsDeploymentReady(deployment) || !HasRemainingClaims(deployment) || _claiming.Contains(deployment.ID) ||
                !HasActiveMarker(deployment) || !HasWhitelist(ev.Player, deployment.WhitelistJob) ||
                IsBanned(ev.Player, deployment) || ev.Player.AttachedEntity is not { Valid: true } observer ||
                TerminatingOrDeleted(observer) || !HasComp<GhostComponent>(observer))
                ev.Cancelled = true;
        }
    }

    private void UnregisterExhaustedRole(AmsGhostRoleDeploymentPrototype deployment)
    {
        if (HasRemainingClaims(deployment))
            return;

        var markers = AllEntityQuery<HecuGhostRoleSpawnerComponent, GhostRoleComponent>();
        while (markers.MoveNext(out var uid, out var marker, out var role))
        {
            if (marker.Role.Id == deployment.ID)
                _ghostRoles.UnregisterGhostRole((uid, role));
        }
    }

    private void OnTakeRole(Entity<HecuGhostRoleSpawnerComponent> ent, ref TakeGhostRoleEvent args)
    {
        var player = args.Player;

        if (args.TookRole || !IsAvailableTo(ent.Owner, player) ||
            !ProtoMan.TryIndex(ent.Comp.Role, out var deployment) || !TryComp<GhostRoleComponent>(ent, out var role) ||
            role.Taken || MetaData(ent).EntityPaused || player.Status != SessionStatus.InGame ||
            !_players.TryGetSessionById(player.UserId, out var connected) || connected != player ||
            player.AttachedEntity is not { Valid: true } observer || TerminatingOrDeleted(observer) ||
            !HasComp<GhostComponent>(observer) || !TryComp<ActorComponent>(observer, out var actor) || actor.PlayerSession != player ||
            !_discord.CanJoinRound(player.UserId) || !_transform.TryGetMapOrGridCoordinates(ent.Owner, out var coords) ||
            !ProtoMan.TryIndex(deployment.Settings, out _) || !ProtoMan.TryIndex(deployment.Job, out _))
            return;

        var allowed = new IsRoleAllowedEvent(player, [deployment.Job], new List<ProtoId<AntagPrototype>>(deployment.Antags));
        RaiseLocalEvent(ref allowed);
        if (allowed.Cancelled || !IsAvailableTo(ent.Owner, player))
            return;

        var limited = deployment.MaxClaimsPerRound != null;
        if (limited && !_claiming.Add(deployment.ID))
            return;

        try
        {
            var mob = _humanoids.SpawnRandomHumanoid(deployment.Settings.Id, coords.Value, Loc.GetString(deployment.Name));
            if (role.MakeSentient)
                _mind.MakeSentient(mob, role.AllowMovement, role.AllowSpeech);

            EnsureComp<MindContainerComponent>(mob);
            _ghostRoles.GhostRoleInternalCreateMindAndTransfer(player, ent.Owner, mob, role);
            if (!_mind.TryGetMind(player.UserId, out var mindId, out var mind) || mind.OwnedEntity != mob)
            {
                QueueDel(mob);
                return;
            }

            if (limited)
                _claims[deployment.ID] = _claims.GetValueOrDefault(deployment.ID) + 1;

            _roles.MindAddJobRole(mindId.Value, mind, silent: false, jobPrototype: deployment.Job.Id);
            args.TookRole = true;
        }
        finally
        {
            if (limited)
            {
                _claiming.Remove(deployment.ID);
                UnregisterExhaustedRole(deployment);
                _ghostRoles.UpdateAllEui();
            }
        }
    }
}
