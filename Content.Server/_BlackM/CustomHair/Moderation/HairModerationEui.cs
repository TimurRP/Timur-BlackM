using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Server.EUI;
using Content.Shared._BlackM.CustomHair;
using Content.Shared.Administration;
using Content.Shared.Eui;
using Robust.Shared.Network;

namespace Content.Server._BlackM.CustomHair;

public sealed partial class HairModerationEui : BaseEui
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private ILogManager _logs = default!;
    private readonly HairModerationSystem _service;
    private readonly string _initialTarget;
    private readonly HairModerationState _state = new();
    private bool _closed;
    private bool _busy;
    private bool _refresh;
    private bool _expirySeen;
    private int _epoch;

    public HairModerationEui(HairModerationSystem service, string target)
    {
        _service = service;
        _initialTarget = target;
        IoCManager.InjectDependencies(this);
    }

    public override void Opened()
    {
        _admins.OnPermsChanged += Permissions;
        _ = Run(new HairModerationRequest { Action = _initialTarget.Length == 0 ? HairAdminAction.Search : HairAdminAction.Select }, _initialTarget);
    }

    public override void Closed()
    {
        _closed = true;
        _epoch++;
        ClearSelection();
        _state.Owners = Array.Empty<HairAdminOwner>();
        _admins.OnPermsChanged -= Permissions;
        _service.Forget(this);
    }

    private bool Allowed => !_closed && _service.Can(Player, AdminFlags.Moderator);
    private bool Valid(int epoch) => epoch == _epoch && Allowed;
    public override EuiStateBase GetNewState()
    {
        if (!Allowed)
            return new HairModerationState { Serial = _state.Serial, Status = "hair-mod-status-denied" };
        _state.CanManage = _service.Can(Player, AdminFlags.Ban);
        return _state;
    }

    private void Permissions(AdminPermsChangedEventArgs ev)
    {
        if (ev.Player != Player || _closed) return;
        if (!Allowed)
        {
            Close();
            return;
        }
        StateDirty();
    }

    private void ClearPreview()
    {
        _state.PreviewId = null;
        _state.PreviewRevision = 0;
        _state.Pixels = Array.Empty<byte>();
    }

    private void ClearSelection()
    {
        _state.Owner = null;
        _state.Styles = Array.Empty<HairStyleInfo>();
        ClearPreview();
        _expirySeen = false;
    }

    internal void InvalidateStyle(Guid style)
    {
        if (_state.Owner is {} current && _state.Styles.Any(s => s.Id == style))
            Invalidate(current.UserId);
    }

    internal void Invalidate(Guid id)
    {
        if (!Allowed || _state.Owner?.UserId != id)
            return;
        _epoch++;
        ClearPreview();
        _refresh = true;
        StateDirty();
        if (!_busy)
            RefreshSelected();
    }

    internal void CheckExpiry()
    {
        if (!Allowed || _busy || _expirySeen || _state.Owner is not { Banned: true, Expires: {} ends } owner || ends > DateTime.UtcNow)
            return;
        _expirySeen = true;
        Invalidate(owner.UserId);
    }

    private void RefreshSelected()
    {
        _refresh = false;
        if (_state.Owner is {} owner && Allowed)
            _ = Run(new HairModerationRequest { Action = HairAdminAction.Select, OwnerId = owner.UserId, Serial = _state.Serial }, null);
    }

    public override void HandleMessage(EuiMessageBase message)
    {
        if (message is CloseEuiMessage)
        {
            base.HandleMessage(message);
            return;
        }
        if (!Allowed)
        {
            if (!_closed)
                Close();
            return;
        }
        if (message is not HairModerationRequest m || m.Serial <= _state.Serial || m.Serial <= 0)
            return;
        if (_busy)
        {
            _state.Serial = m.Serial;
            _epoch++;
            State("busy");
            return;
        }
        _ = Run(m, null);
    }

    private void State(string key)
    {
        if (!Allowed)
            return;
        _state.Status = "hair-mod-status-" + key;
        StateDirty();
    }

    private static HairAdminOwner Summary(HairAdminAccount a) =>
        new(a.UserId, a.Name, a.Granted, a.Banned, a.BanUntilUtc, a.BanReason);

    private void ApplyOwner(HairAdminAccount data)
    {
        _state.Owner = Summary(data);
        _state.Styles = data.Styles;
        _expirySeen = false;
        for (var i = 0; i < _state.Owners.Length; i++)
        {
            if (_state.Owners[i].UserId == data.UserId)
                _state.Owners[i] = _state.Owner;
        }
    }

    private async Task<bool> LoadPreview(Guid ownerId, Guid styleId, int revision, int epoch)
    {
        ClearPreview();
        if (!Valid(epoch) || _state.Owner?.UserId != ownerId ||
            !_state.Styles.Any(s => s.Id == styleId && s.Revision == revision))
            return false;
        var user = new NetUserId(ownerId);
        var style = await _db.GetHairStyleAsync(user, styleId);
        if (!Valid(epoch) || style == null || style.Revision != revision)
            return false;
        var bytes = await _db.GetHairAssetAsync(style.AssetHash);
        if (!Valid(epoch))
            return false;
        var check = await _db.GetHairStyleAsync(user, styleId);
        if (!Valid(epoch) || check?.Revision != revision || check.AssetHash != style.AssetHash || bytes == null ||
            !HairPixelCodec.TryCanonicalize(bytes, out var canonical) || Convert.ToHexStringLower(SHA256.HashData(canonical)) != style.AssetHash)
            return false;
        _state.PreviewId = styleId;
        _state.PreviewRevision = revision;
        _state.Pixels = canonical;
        return true;
    }

    private async Task Run(HairModerationRequest m, string? initial)
    {
        if (!Allowed) return;
        _state.Serial = m.Serial;
        var mutation = m.Action is HairAdminAction.Delete or HairAdminAction.Grant or HairAdminAction.Revoke or HairAdminAction.Unban or HairAdminAction.Ban;
        if (!_service.Begin(Player, mutation))
        {
            State("limited");
            return;
        }
        _busy = true;
        var epoch = ++_epoch;
        try
        {
            if (m.Query == null || m.Query.Length > 64 || m.Query.Any(char.IsControl) || m.Reason == null ||
                m.Reason.Length > 256 || m.Reason.Any(char.IsControl) || m.Page is < 0 or > 100000 ||
                m.Minutes is < 0 or > 5256000 || m.Minutes != 0 && m.Action != HairAdminAction.Ban)
            {
                State("invalid");
                return;
            }
            State("loading");
            if (m.Action == HairAdminAction.Search)
            {
                ClearSelection();
                var q = m.Query.Trim();
                _state.Query = q;
                _state.Page = m.Page;
                _state.Owners = Array.Empty<HairAdminOwner>();
                _state.HasNext = false;
                if (q.Length == 1)
                {
                    State("invalid");
                    return;
                }
                var rows = await _db.SearchHairAdminAccountsAsync(q, m.Page);
                if (!Valid(epoch)) return;
                var next = rows.Length == 12 && m.Page < 100000 &&
                    (await _db.SearchHairAdminAccountsAsync(q, m.Page + 1)).Length != 0;
                if (!Valid(epoch)) return;
                _state.Owners = rows.Select(Summary).ToArray();
                _state.HasNext = next;
                State("ready");
                return;
            }
            if (m.Action == HairAdminAction.Select)
            {
                ClearSelection();
                var key = string.IsNullOrEmpty(initial) ? m.OwnerId.ToString() : initial;
                var selected = await _db.GetHairAdminAccountAsync(key);
                if (!Valid(epoch)) return;
                if (selected == null)
                    State("not-found");
                else
                {
                    ApplyOwner(selected);
                    var ok = true;
                    if (selected.Styles is [var only])
                        ok = await LoadPreview(selected.UserId, only.Id, only.Revision, epoch);
                    if (Valid(epoch)) State(ok ? "ready" : "conflict");
                }
                return;
            }

            if (_state.Owner is not {} owner || owner.UserId != m.OwnerId || m.OwnerId == Guid.Empty)
            {
                State("conflict");
                return;
            }
            if (m.Action == HairAdminAction.Preview || m.Action == HairAdminAction.Delete)
            {
                var current = _state.Styles.FirstOrDefault(s => s.Id == m.StyleId && s.Revision == m.Revision);
                if (current == null || m.Revision < 1)
                {
                    ClearPreview();
                    State("conflict");
                    return;
                }
            }

            if (m.Action == HairAdminAction.Preview)
            {
                var found = await LoadPreview(owner.UserId, m.StyleId, m.Revision, epoch);
                if (Valid(epoch)) State(found ? "ready" : "conflict");
                return;
            }

            if (!mutation)
            {
                State("invalid");
                return;
            }
            var op = m.Action switch
            {
                HairAdminAction.Delete => HairAdminOperation.Delete,
                HairAdminAction.Grant => HairAdminOperation.Grant,
                HairAdminAction.Revoke => HairAdminOperation.Revoke,
                HairAdminAction.Unban => HairAdminOperation.Unban,
                HairAdminAction.Ban => HairAdminOperation.Ban,
                _ => throw new InvalidOperationException()
            };
            var why = m.Reason.Trim();
            if ((m.Action is HairAdminAction.Ban or HairAdminAction.Delete) && why.Length == 0)
            {
                State("invalid");
                return;
            }
            if (m.Action != HairAdminAction.Delete && !_service.Can(Player, AdminFlags.Ban))
            {
                State("denied");
                return;
            }
            DateTime? expires = m.Action == HairAdminAction.Ban && m.Minutes != 0 ? DateTime.UtcNow.AddMinutes(m.Minutes) : null;
            var committed = await _service.Change(owner.UserId, Player, "panel", op, why, expires,
                m.Action == HairAdminAction.Delete ? m.StyleId : null, m.Action == HairAdminAction.Delete ? m.Revision : 0, this);
            if (!Valid(epoch))
            {
                if (Allowed && _state.Owner?.UserId == owner.UserId)
                    _refresh = true;
                return;
            }
            ClearPreview();
            var after = await _db.GetHairAdminAccountAsync(owner.UserId.ToString());
            if (!Valid(epoch)) return;
            if (after != null)
                ApplyOwner(after);
            else
                ClearSelection();
            State(committed ? "done" : "conflict");
        }
        catch (Exception ex)
        {
            _logs.GetSawmill("custom_hair.moderation").Error($"Panel operation {m.Action} failed: {ex}");
            if (Valid(epoch)) State("failed");
        }
        finally
        {
            _service.End(Player);
            _busy = false;
            if (_refresh && Allowed)
                RefreshSelected();
        }
    }
}
