using Content.Shared.GameTicking;
using Robust.Shared.Player;

namespace Content.Client._BlackM.Announcement;

public sealed partial class AnnouncementJournalReadSystem : EntitySystem
{
    private const int MaxRemembered = 512;
    private readonly HashSet<long> _read = new();
    private readonly Queue<long> _order = new();

    internal IReadOnlySet<long> ReadEntries => _read;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LocalPlayerAttachedEvent>(_ => Clear());
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => Clear());
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(_ => Clear());
    }

    internal void MarkRead(long id)
    {
        if (!_read.Add(id))
            return;

        _order.Enqueue(id);
        if (_order.Count > MaxRemembered)
            _read.Remove(_order.Dequeue());
    }

    private void Clear()
    {
        _read.Clear();
        _order.Clear();
    }
}
