using System.Linq;
using Content.Shared._BlackM.CustomHair;
using Robust.Shared.Network;

namespace Content.Server._BlackM.CustomHair;

public sealed partial class CustomHairServerSystem
{
    private readonly Dictionary<NetUserId, uint> _moderationLookups = new();
    private uint _moderationSequence;
    private readonly Dictionary<NetUserId, DateTime> _drawingExpirations = new();
    private TimeSpan _nextDrawingExpiryCheck;

    private void TrackDrawingExpiration(NetUserId owner, DateTime? until)
    {
        if (until is { } expiry)
            _drawingExpirations[owner] = expiry;
        else
            _drawingExpirations.Remove(owner);
    }

    private void CheckDrawingExpirations(TimeSpan now)
    {
        if (_drawingExpirations.Count == 0 || now < _nextDrawingExpiryCheck)
            return;
        _nextDrawingExpiryCheck = now + TimeSpan.FromSeconds(1);
        var utc = DateTime.UtcNow;
        foreach (var (owner, expiry) in _drawingExpirations.ToArray())
        {
            if (!_players.TryGetSessionById(owner, out var session) || !session.Channel.IsConnected)
                _drawingExpirations.Remove(owner);
            else if (utc >= expiry)
            {
                _drawingExpirations.Remove(owner);
                RefreshModeratedAccess(owner);
            }
        }
    }

    public void NotifyModeratedDeletion(NetUserId owner, Guid id)
    {
        if (id == Guid.Empty)
            return;
        _prefs.RefreshCustomHairStyle(owner, id, null);
        StyleDeleted?.Invoke(id);
        if (_players.TryGetSessionById(owner, out var session) && session.Channel.IsConnected)
        {
            session.Channel.SendMessage(new MsgHairReply
            {
                Kind = HairRequestKind.ModeratedRemoval,
                Code = HairReplyCode.Ok,
                StyleId = id,
            });
        }
    }

    public async void RefreshModeratedAccess(NetUserId owner)
    {
        if (!_players.TryGetSessionById(owner, out var session) || !session.Channel.IsConnected)
            return;
        var ticket = ++_moderationSequence;
        _moderationLookups[owner] = ticket;
        try
        {
            var access = await _db.GetHairDrawingAccessAsync(owner);
            if (_moderationLookups.GetValueOrDefault(owner) == ticket &&
                _players.TryGetSessionById(owner, out var current) && current == session && current.Channel.IsConnected)
            {
                TrackDrawingExpiration(owner, access.ExpiresUtc);
                PublishAccess(current, access.CanDraw);
            }
        }
        catch (Exception e)
        {
            Log.Error($"Could not refresh custom hair drawing privileges for {owner}: {e}");
            if (_moderationLookups.GetValueOrDefault(owner) == ticket && session.Channel.IsConnected)
                TrackDrawingExpiration(owner, DateTime.UtcNow.AddSeconds(15));
        }
        finally
        {
            if (_moderationLookups.GetValueOrDefault(owner) == ticket)
                _moderationLookups.Remove(owner);
        }
    }
}