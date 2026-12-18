using Robust.Shared.Utility;
using Content.Server._BlackM.DiscordAuth;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server.GameTicking;

public sealed partial class ServerGameTicker
{
    [Dependency] private DiscordAuthManager _discordAuth = default!;
    private readonly HashSet<NetUserId> _pendingDiscordJoin = new();
    internal bool CanAttachDiscordPlayer(ICommonSession session)
        => session.AttachedEntity != null || _discordAuth.CanJoinRound(session.UserId);

    private bool CheckDiscordJoin(ICommonSession session)
    {
        if (_discordAuth.CanJoinRound(session.UserId))
            return true;

        _discordAuth.NotifyJoinBlocked(session);
        return false;
    }

    private void OnDiscordAuthVerified(object? sender, ICommonSession session)
    {
        if (session.Status != SessionStatus.InGame || !_discordAuth.CanJoinRound(session.UserId)
            || !_pendingDiscordJoin.Remove(session.UserId))
            return;

        if (UserHasJoinedGame(session.UserId))
            return;

        if (Mind.TryGetMind(session.UserId, out var mindId, out _))
            _pvsOverride.AddSessionOverride(mindId.Value, session);

        CompleteGameConnection(session, alreadyInLobby: true);
    }

    private bool TryEnterDiscordLobby(ICommonSession session, bool reconnecting)
    {
        if (_discordAuth.CanJoinRound(session.UserId))
            return false;

        PlayerJoinLobby(session);
        if (!LobbyEnabled || reconnecting)
        {
            _pendingDiscordJoin.Add(session.UserId);
            CheckDiscordJoin(session);
        }

        return true;
    }

    private void CompleteGameConnection(ICommonSession session, bool alreadyInLobby = false)
    {
        if (!Mind.TryGetMind(session.UserId, out var mindId, out var mind))
        {
            if (!LobbyEnabled)
                SpawnWaitDb();
            else if (!alreadyInLobby)
                PlayerJoinLobby(session);
            return;
        }

        if (mind.CurrentEntity == null || Deleted(mind.CurrentEntity))
        {
            DebugTools.Assert(mind.CurrentEntity == null, "a mind's current entity was deleted without updating the mind");
            SpawnWaitDb(observer: true);
            return;
        }

        if (_playerManager.SetAttachedEntity(session, mind.CurrentEntity))
        {
            PlayerJoinGame(session);
        }
        else
        {
            Log.Error(
                $"Failed to attach player {session} with mind {ToPrettyString(mindId)} to its current entity {ToPrettyString(mind.CurrentEntity)}");
            SpawnWaitDb(observer: true);
        }

        async void SpawnWaitDb(bool observer = false)
        {
            try
            {
                await _userDb.WaitLoadComplete(session);
            }
            catch (OperationCanceledException)
            {
                Log.Debug($"Database load cancelled while waiting to spawn {session}");
                return;
            }

            if (observer)
                JoinAsObserver(session);
            else
                SpawnPlayer(session, EntityUid.Invalid);
        }
    }
}
