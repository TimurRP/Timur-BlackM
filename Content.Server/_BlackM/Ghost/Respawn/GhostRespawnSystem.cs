using Content.Server.GameTicking;
using Content.Shared._BlackM.CCVar;
using Content.Shared._BlackM.Ghost.Respawn;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.Ghost.Respawn;

public sealed partial class GhostRespawnSystem : EntitySystem
{
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _config = default!;

    private readonly Dictionary<NetUserId, TimeSpan> _firstGhostAt = new();
    private int _lastDelay = -1;

    private int Delay => _ticker.RunLevel == GameRunLevel.InRound && _ticker.LobbyEnabled &&
                         !_ticker.DummyTicker && !_ticker.DisallowLateJoin
        ? _config.GetCVar(BlackMCVars.GhostRespawnDelay)
        : -1;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerAttachedEvent>(OnAttached);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(ev => _firstGhostAt.Remove(ev.Player.UserId));
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _firstGhostAt.Clear());
        SubscribeNetworkEvent<GhostRespawnRequestEvent>(OnRequest);
    }

    private void OnAttached(PlayerAttachedEvent args)
    {
        var uid = args.Entity;
        if (!HasComp<GhostComponent>(uid))
            return;

        _firstGhostAt.TryAdd(args.Player.UserId, _timing.CurTime);
        SetDeadline(uid, EnsureComp<GhostRespawnComponent>(uid), args.Player.UserId, Delay);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var delay = Delay;
        if (delay == _lastDelay)
            return;

        _lastDelay = delay;
        var query = EntityQueryEnumerator<GhostRespawnComponent, ActorComponent>();
        while (query.MoveNext(out var uid, out var respawn, out var actor))
            SetDeadline(uid, respawn, actor.PlayerSession.UserId, delay);
    }

    private TimeSpan? Deadline(NetUserId user, int delay)
    {
        return delay >= 0 && _firstGhostAt.TryGetValue(user, out var start)
            ? start + TimeSpan.FromSeconds(delay)
            : null;
    }

    private void SetDeadline(EntityUid uid, GhostRespawnComponent respawn, NetUserId user, int delay)
    {
        var deadline = Deadline(user, delay);
        if (respawn.AvailableAt == deadline)
            return;

        respawn.AvailableAt = deadline;
        Dirty(uid, respawn);
    }

    private void OnRequest(GhostRespawnRequestEvent msg, EntitySessionEventArgs args)
    {
        TryRespawn(args.SenderSession);
    }

    public bool TryRespawn(ICommonSession session)
    {
        if (session.AttachedEntity is not { Valid: true } uid ||
            TerminatingOrDeleted(uid) ||
            !HasComp<GhostComponent>(uid) ||
            !TryComp<ActorComponent>(uid, out var actor) || actor.PlayerSession != session ||
            !_ticker.UserHasJoinedGame(session.UserId) ||
            Deadline(session.UserId, Delay) is not { } deadline || _timing.CurTime < deadline ||
            !_minds.TryGetMind(session, out _, out var mind) || mind.CurrentEntity != uid ||
            mind.IsVisitingEntity && !_minds.IsCharacterDeadPhysically(mind))
            return false;

        _firstGhostAt.Remove(session.UserId);
        _ticker.Respawn(session);
        return true;
    }
}
