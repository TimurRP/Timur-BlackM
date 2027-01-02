using System.Threading;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._BlackM.Belly;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._BlackM.Belly;

public sealed partial class BellyAccessSystem : SharedBellyAccessSystem
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private UserDbDataManager _userDb = default!;
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedVisualBodySystem _visualBody = default!;

    private readonly Dictionary<NetUserId, bool> _access = new();

    public override void Initialize()
    {
        base.Initialize();
        _userDb.AddOnLoadPlayer(LoadData);
        _userDb.AddOnFinishLoad(FinishLoad);
        _userDb.AddOnPlayerDisconnect(Disconnected);

        _players.PlayerStatusChanged += OnPlayerStatus;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnPlayerStatus;
    }

    public override bool HasAccess(ICommonSession session)
    {
        return _access.GetValueOrDefault(session.UserId);
    }

    public async Task<bool> SetAccess(NetUserId user, bool granted)
    {
        if (!await _db.SetBellyGrantedAsync(user, granted))
            return false;

        if (!_players.TryGetSessionById(user, out var session))
            return true;

        _access[user] = granted;
        Send(session);
        if (granted)
            return true;

        if (_preferences is ServerPreferencesManager manager)
            manager.RefreshBellyAccess(session);

        if (session.AttachedEntity is { } body)
            StripBody(body);

        return true;
    }

    private async Task LoadData(ICommonSession session, CancellationToken cancel)
    {
        var granted = await _db.GetBellyGrantedAsync(session.UserId);
        cancel.ThrowIfCancellationRequested();
        _access[session.UserId] = granted == true;
    }

    private void FinishLoad(ICommonSession session)
    {
        Send(session);
    }

    private void Disconnected(ICommonSession session)
    {
        _access.Remove(session.UserId);
    }

    private void OnPlayerStatus(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.InGame)
            Send(args.Session);
    }

    private void Send(ICommonSession session)
    {
        RaiseNetworkEvent(new BellyAccessStateEvent(HasAccess(session)), session);
    }

    public void StripBody(EntityUid body)
    {
        if (!_visualBody.TryGatherMarkingsData(body, null, out _, out _, out var applied))
            return;

        var changed = new Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>();
        foreach (var (organ, layers) in applied)
        {
            if (!layers.TryGetValue(BellyAccess.Layer, out var list))
                continue;

            var kept = list.FindAll(m => !BellyAccess.IsBellyMarking(_proto, m.MarkingId));
            if (kept.Count == list.Count)
                continue;

            changed[organ] = new Dictionary<HumanoidVisualLayers, List<Marking>> { [BellyAccess.Layer] = kept };
        }

        if (changed.Count > 0)
            _visualBody.ApplyMarkings(body, changed);
    }
}
