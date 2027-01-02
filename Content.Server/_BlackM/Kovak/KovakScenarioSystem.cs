using System.Linq;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Server.Maps;
using Content.Server._BlackM.StartingLoot;
using Content.Server.Voting;
using Content.Server.Voting.Managers;
using Content.Shared._BlackM.CCVar;
using Content.Shared._BlackM.Kovak;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Events;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.Kovak;

public sealed partial class KovakScenarioSystem : EntitySystem
{
    [Dependency] private IVoteManager _votes = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private IGameMapManager _maps = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IChatManager _chat = default!;

    public KovakScenario Scenario { get; private set; } = KovakScenario.Pending;
    public bool IsCanonical => Scenario == KovakScenario.Canonical;
    public bool IsCanonicalRound => _frozen && IsCanonical;

    private IVoteHandle? _activeVote;
    private double _activeReserveSeconds;
    private bool _voteStarted;
    private bool _frozen;
    private int _lastBroadcastRound = -1;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
        SubscribeLocalEvent<LoadingMapsEvent>(OnLoadingMaps);
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);
        SubscribeLocalEvent<PlayerJoinedLobbyEvent>(OnPlayerJoinedLobby);
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
        DetachVote();
        base.Shutdown();
    }

    private void OnCleanup(RoundRestartCleanupEvent ev)
    {
        DetachVote();
        _voteStarted = false;
        _frozen = false;
        Scenario = KovakScenario.Pending;
        _lastBroadcastRound = -1;
    }

    private void OnLoadingMaps(LoadingMapsEvent ev)
    {
        Freeze(ev.Maps.Count > 0 && IsKovakMap(ev.Maps[0].ID));
    }

    private void OnRoundStarting(RoundStartingEvent ev)
    {
        ResolveBeforeStart();
    }

    public void ResolveBeforeStart()
    {
        Freeze(IsKovakLobby());
    }

    private void Freeze(bool applies)
    {
        if (_frozen)
            return;

        _frozen = true;
        if (Scenario == KovakScenario.Pending || !applies)
            Finish(KovakScenario.Default, applies || _voteStarted);
        else
            DetachVote();

        BroadcastState();
    }

    private static bool IsKovakMap(string id) => id is "bmesamonorail" or "BlackMDev";

    private bool IsKovakLobby()
    {
        if (_maps.GetSelectedMap() is { } map)
            return IsKovakMap(map.ID);

        var pool = _ticker.Preset?.MapPool ?? _cfg.GetCVar(CCVars.GameMapPool);
        return pool.Id == "BmesaMapPool";
    }

    private bool HasVoters() => _players.Sessions.Any(p => p.Status == SessionStatus.InGame);

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_ticker.DummyTicker)
            return;

        if (_lastBroadcastRound != _ticker.RoundId)
            BroadcastState();

        AdvanceLobbyVote();
    }

    public bool CanStartStartingLootVote()
    {
        if (!IsKovakLobby())
            return true;

        AdvanceLobbyVote();
        return Scenario != KovakScenario.Pending;
    }

    public bool TryStartManualVote(out int seconds, out string error)
    {
        seconds = 0;
        error = string.Empty;
        if (_ticker.DummyTicker || _ticker.RunLevel != GameRunLevel.PreRoundLobby || !_ticker.LobbyEnabled)
            error = "cmd-kovakvote-lobby-only";
        else if (_frozen)
            error = "cmd-kovakvote-locked";
        else if (_ticker.Paused)
            error = "cmd-kovakvote-paused";
        else if (!IsKovakLobby())
            error = "cmd-kovakvote-map";
        else if (!HasVoters())
            error = "cmd-kovakvote-no-voters";
        else if (_activeVote != null)
            error = "cmd-kovakvote-already-active";

        if (error.Length != 0)
            return false;

        var loot = EntityManager.System<StartingLootVoteSystem>();
        if (loot.VoteInProgress)
        {
            error = "cmd-kovakvote-loot-active";
            return false;
        }

        var roundStart = _ticker.BlackMStartingLootRoundStart;
        if (roundStart == TimeSpan.Zero || !_ticker.CanUpdateMap())
        {
            error = "cmd-kovakvote-locked";
            return false;
        }

        var reserve = GetVoteReserve(loot, true);
        var available = (roundStart - _timing.CurTime).TotalSeconds - reserve;
        if (available < 6)
        {
            error = "cmd-kovakvote-too-late";
            return false;
        }

        seconds = (int) Math.Min(30, available - 1);
        StartVote(TimeSpan.FromSeconds(seconds), reserve);
        return true;
    }

    private double GetVoteReserve(StartingLootVoteSystem loot, bool manual)
    {
        var preloadReserve = _ticker.RoundPreloadTime.TotalSeconds + 2;
        if (manual && (loot.VoteStarted || !_cfg.GetCVar(BlackMCVars.StartingLootVoteRequired)))
            return preloadReserve;

        var standardReserve = Math.Max(60, _cfg.GetCVar(BlackMCVars.StartingLootVoteStartSeconds));
        return _ticker.LobbyDuration.TotalSeconds >= standardReserve + 30
            ? Math.Max(preloadReserve, standardReserve)
            : Math.Max(preloadReserve, Math.Min(standardReserve, _ticker.LobbyDuration.TotalSeconds * 0.5));
    }

    private void AdvanceLobbyVote()
    {
        if (_frozen || _ticker.DummyTicker || _ticker.RunLevel != GameRunLevel.PreRoundLobby ||
            !_ticker.LobbyEnabled || _ticker.Paused)
            return;

        if (!IsKovakLobby())
        {
            if (_voteStarted && Scenario != KovakScenario.Default)
                Finish(KovakScenario.Default, true);
            return;
        }

        var roundStart = _ticker.BlackMStartingLootRoundStart;
        if (Scenario != KovakScenario.Pending || roundStart == TimeSpan.Zero)
            return;

        if (!HasVoters())
        {
            if (_activeVote != null)
                Finish(KovakScenario.Default, true);
            return;
        }

        var remaining = (roundStart - _timing.CurTime).TotalSeconds;
        if (_activeVote != null)
        {
            if (remaining <= _activeReserveSeconds)
                Finish(KovakScenario.Default, true);
            return;
        }

        if (_voteStarted)
            return;

        var loot = EntityManager.System<StartingLootVoteSystem>();
        var reserve = GetVoteReserve(loot, false);
        var available = remaining - reserve;
        if (loot.VoteInProgress || available < 6)
        {
            Finish(KovakScenario.Default, true);
            return;
        }

        StartVote(TimeSpan.FromSeconds(Math.Min(30, available - 1)), reserve);
    }

    private void StartVote(TimeSpan duration, double reserve)
    {
        var options = new VoteOptions
        {
            Title = Loc.GetString("blackm-kovak-scenario-vote-title"),
            InitiatorText = Loc.GetString("blackm-kovak-scenario-vote-initiator"),
            Duration = duration
        };
        options.Options.Add((Loc.GetString("blackm-kovak-scenario-default"), KovakScenario.Default));
        options.Options.Add((Loc.GetString("blackm-kovak-scenario-canonical"), KovakScenario.Canonical));

        _activeVote = _votes.CreateVote(options);
        _activeReserveSeconds = reserve;
        _voteStarted = true;
        _activeVote.OnFinished += OnVoteFinished;
        _activeVote.OnCancelled += OnVoteCancelled;
        if (Scenario != KovakScenario.Pending)
        {
            Scenario = KovakScenario.Pending;
            BroadcastState();
        }

        _chat.DispatchServerAnnouncement(options.Title);
    }

    private void OnVoteFinished(IVoteHandle vote, VoteFinishedEventArgs args)
    {
        if (!ReferenceEquals(vote, _activeVote) || _frozen)
            return;

        var result = vote.CastVotes.Count > 0 && args.Winner is KovakScenario.Canonical && IsKovakLobby()
            ? KovakScenario.Canonical
            : KovakScenario.Default;
        Finish(result, true);
    }

    private void OnVoteCancelled(IVoteHandle vote)
    {
        if (!ReferenceEquals(vote, _activeVote) || _frozen)
            return;

        Finish(KovakScenario.Default, true);
    }

    private void Finish(KovakScenario result, bool announce)
    {
        DetachVote();
        if (Scenario == result)
            return;

        Scenario = result;
        BroadcastState();
        if (announce)
        {
            var option = Loc.GetString(IsCanonical ? "blackm-kovak-scenario-canonical" : "blackm-kovak-scenario-default");
            _chat.DispatchServerAnnouncement(Loc.GetString("blackm-kovak-scenario-vote-result", ("scenario", option)));
        }
    }

    private void DetachVote()
    {
        var vote = _activeVote;
        _activeVote = null;
        if (vote == null)
            return;

        vote.OnFinished -= OnVoteFinished;
        vote.OnCancelled -= OnVoteCancelled;
        if (!vote.Finished)
            vote.Cancel();
    }

    private KovakScenarioStateEvent State() => new(_ticker.RoundId, Scenario);

    private void BroadcastState()
    {
        _lastBroadcastRound = _ticker.RoundId;
        RaiseNetworkEvent(State(), Filter.Empty().AddPlayers(_players.NetworkedSessions));
    }

    private void OnPlayerJoinedLobby(PlayerJoinedLobbyEvent ev)
    {
        RaiseNetworkEvent(State(), ev.PlayerSession.Channel);
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs ev)
    {
        if (ev.NewStatus == SessionStatus.InGame)
            RaiseNetworkEvent(State(), ev.Session.Channel);
    }
}
