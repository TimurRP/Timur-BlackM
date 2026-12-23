using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Server.EUI;
using Content.Shared.Administration;
using Content.Shared._BlackM.CustomHair;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.CustomHair;

public sealed partial class HairModerationSystem : EntitySystem
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private EuiManager _euis = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private CustomHairServerSystem _hair = default!;

    private sealed class Budget
    {
        public readonly Queue<TimeSpan> Reads = new();
        public readonly Queue<TimeSpan> Writes = new();
        public TimeSpan Last;
        public int Pending;
    }

    private readonly Dictionary<Guid, Budget> _budget = new();
    private readonly Dictionary<ICommonSession, HairModerationEui> _windows = new();
    private TimeSpan _cleanup;
    private int _pending;
    private Guid? _moderatedDeletion;

    public override void Initialize()
    {
        _hair.StyleSaved += StyleUpdated;
        _hair.StyleDeleted += StyleRemoved;
    }

    public override void Shutdown()
    {
        _hair.StyleSaved -= StyleUpdated;
        _hair.StyleDeleted -= StyleRemoved;
    }

    private void StyleUpdated(HairStyleInfo style) => StyleRemoved(style.Id);

    private void StyleRemoved(Guid id)
    {
        if (id == _moderatedDeletion)
            return;
        foreach (var panel in _windows.Values.ToArray())
            panel.InvalidateStyle(id);
    }

    internal bool Can(ICommonSession actor, AdminFlags flag) =>
        actor.Channel.IsConnected && _admins.HasAdminFlag(actor, flag);

    internal bool Begin(ICommonSession? actor, bool write)
    {
        var who = actor?.UserId.UserId ?? Guid.Empty;
        if (!_budget.TryGetValue(who, out var b))
            _budget.Add(who, b = new Budget());
        var now = _time.RealTime;
        b.Last = now;
        var queue = write ? b.Writes : b.Reads;
        while (queue.TryPeek(out var t) && now - t >= TimeSpan.FromSeconds(10))
            queue.Dequeue();
        if (b.Pending >= 3 || _pending >= 24 || queue.Count >= (write ? 5 : 28))
            return false;
        queue.Enqueue(now);
        b.Pending++;
        _pending++;
        return true;
    }

    internal void End(ICommonSession? actor)
    {
        _budget[actor?.UserId.UserId ?? Guid.Empty].Pending--;
        _pending--;
    }

    public override void Update(float frameTime)
    {
        var now = _time.RealTime;
        if (now < _cleanup)
            return;
        _cleanup = now + TimeSpan.FromSeconds(5);
        foreach (var id in _budget.Where(p => p.Value.Pending == 0 && now - p.Value.Last >= TimeSpan.FromMinutes(1)).Select(p => p.Key).ToArray())
            _budget.Remove(id);
        foreach (var window in _windows.Values.ToArray())
            window.CheckExpiry();
    }

    internal void Open(ICommonSession actor, string target)
    {
        if (!Can(actor, AdminFlags.Moderator))
            return;
        if (_windows.TryGetValue(actor, out var previous))
            previous.Close();
        var panel = new HairModerationEui(this, target);
        _windows.Add(actor, panel);
        _euis.OpenEui(panel, actor);
    }

    internal void Forget(HairModerationEui window)
    {
        if (_windows.GetValueOrDefault(window.Player) == window)
            _windows.Remove(window.Player);
    }

    internal async Task<bool> Change(Guid owner, ICommonSession? actor, string source, HairAdminOperation operation,
        string reason, DateTime? until = null, Guid? style = null, int revision = 0, HairModerationEui? origin = null)
    {
        var flag = operation == HairAdminOperation.Delete ? AdminFlags.Moderator : AdminFlags.Ban;
        if (actor != null && (!Can(actor, flag) || (origin != null && !Can(actor, AdminFlags.Moderator))))
            return false;
        var target = new NetUserId(owner);
        if (!await _db.ModerateHairAsync(target, actor?.UserId, source, operation, reason, until, style, revision))
            return false;
        if (operation == HairAdminOperation.Delete && style is {} deleted)
        {
            _moderatedDeletion = deleted;
            try
            {
                _hair.NotifyModeratedDeletion(target, deleted);
            }
            finally
            {
                _moderatedDeletion = null;
            }
        }
        else
            _hair.RefreshModeratedAccess(target);
        foreach (var window in _windows.Values.ToArray())
        {
            if (window != origin)
                window.Invalidate(owner);
        }
        return true;
    }
}
