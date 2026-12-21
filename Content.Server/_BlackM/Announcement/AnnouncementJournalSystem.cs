using System.Linq;
using Content.Shared._BlackM.Announcement;
using Content.Shared.ActionBlocker;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._BlackM.Announcement;

public sealed partial class AnnouncementJournalSystem : EntitySystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private ActionBlockerSystem _actions = default!;
    [Dependency] private GameTicker _ticker = default!;

    private const int EntryLimit = 64;
    private const int AccountLimit = 512;

    private readonly List<StoredAnnouncement> _publicHistory = new();
    private readonly Dictionary<NetUserId, AccountHistory> _privateHistory = new();
    private readonly Dictionary<EntityUid, List<StoredAnnouncement>> _eventEntries = new();
    private readonly HashSet<long> _usedIds = new();
    private readonly HashSet<(EntityUid Journal, EntityUid Viewer)> _openViews = new();
    private readonly HashSet<NetUserId> _dirtyAccounts = new();
    private long _order;
    private bool _dirtyPublic;

    private sealed class StoredAnnouncement(
        AnnouncementJournalEntry entry,
        long order,
        EntityUid? eventRule,
        HashSet<NetUserId>? audience)
    {
        public AnnouncementJournalEntry Entry = entry;
        public readonly long Order = order;
        public readonly EntityUid? EventRule = eventRule;
        public readonly HashSet<NetUserId>? Audience = audience;
        public int References;
    }

    private sealed class AccountHistory
    {
        public readonly List<StoredAnnouncement> Entries = new();
        public long LastWrite;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AnnouncementJournalComponent, UseInHandEvent>(OnUse);
        SubscribeLocalEvent<AnnouncementJournalComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<AnnouncementJournalComponent, GotUnequippedHandEvent>(OnUnequipped);
        SubscribeLocalEvent<AnnouncementJournalComponent, BoundUserInterfaceMessageAttempt>(OnAttempt);
        SubscribeLocalEvent<AnnouncementJournalComponent, BoundUIOpenedEvent>(OnOpened);
        SubscribeLocalEvent<AnnouncementJournalComponent, BoundUIClosedEvent>(OnClosed);
        SubscribeLocalEvent<AnnouncementJournalComponent, AnnouncementJournalRequestMessage>(OnRequest);
        SubscribeLocalEvent<GameRuleStartedEvent>(OnEventStarted);
        SubscribeLocalEvent<GameRuleEndedEvent>(OnEventEnded);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    internal void Record(
        string sender,
        string title,
        string text,
        Color accent,
        IEnumerable<ICommonSession> recipients,
        bool publiclyAvailable = false,
        EntityUid? eventRule = null,
        bool eventCompleted = false)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        if (eventCompleted && eventRule is { } ended)
            SetEventStatus(ended, AnnouncementJournalEntryStatus.Completed);

        var audience = publiclyAvailable ? null : recipients.Select(session => session.UserId).ToHashSet();
        if (audience is { Count: 0 })
            return;

        var status = eventCompleted
            ? AnnouncementJournalEntryStatus.Completed
            : eventRule is { } rule && HasComp<ActiveGameRuleComponent>(rule)
                ? AnnouncementJournalEntryStatus.Active
                : AnnouncementJournalEntryStatus.Announcement;

        long id;
        do
        {
            id = Random.Shared.NextInt64(1, long.MaxValue);
        } while (!_usedIds.Add(id));

        var line = new AnnouncementJournalEntry(id, _ticker.RoundDuration(), sender, title, text, accent, status);
        var record = new StoredAnnouncement(line, ++_order, eventCompleted ? null : eventRule, audience);
        if (audience == null)
        {
            Append(_publicHistory, record);
        }
        else
        {
            foreach (var userId in audience)
            {
                if (!_privateHistory.TryGetValue(userId, out var account))
                {
                    if (_privateHistory.Count >= AccountLimit)
                    {
                        var oldest = _privateHistory.OrderBy(pair => pair.Value.LastWrite).First();
                        foreach (var old in oldest.Value.Entries)
                            Release(old);

                        _privateHistory.Remove(oldest.Key);
                        _dirtyAccounts.Add(oldest.Key);
                    }

                    _privateHistory.Add(userId, account = new AccountHistory());
                }

                Append(account.Entries, record);
                account.LastWrite = _order;
            }
        }

        if (record.References == 0)
        {
            _usedIds.Remove(record.Entry.Id);
            return;
        }

        if (record.EventRule is { } eventUid)
        {
            if (!_eventEntries.TryGetValue(eventUid, out var entries))
                _eventEntries[eventUid] = entries = new List<StoredAnnouncement>();
            entries.Add(record);
        }

        MarkDirty(record);
    }

    private void Append(List<StoredAnnouncement> history, StoredAnnouncement record)
    {
        if (history.Count >= EntryLimit)
        {
            var index = history.FindIndex(item => item.Entry.Status != AnnouncementJournalEntryStatus.Active);
            if (index < 0)
            {
                if (record.Entry.Status != AnnouncementJournalEntryStatus.Active)
                    return;

                index = 0;
            }

            Release(history[index]);
            history.RemoveAt(index);
        }

        record.References++;
        history.Add(record);
    }

    private void Release(StoredAnnouncement record)
    {
        if (--record.References != 0)
            return;

        _usedIds.Remove(record.Entry.Id);
        if (record.EventRule is { } rule && _eventEntries.TryGetValue(rule, out var entries) &&
            entries.Remove(record) && entries.Count == 0)
            _eventEntries.Remove(rule);
    }

    private void MarkDirty(StoredAnnouncement record)
    {
        if (record.Audience == null)
            _dirtyPublic = true;
        else
            _dirtyAccounts.UnionWith(record.Audience);
    }

    private void SetEventStatus(EntityUid rule, AnnouncementJournalEntryStatus status)
    {
        if (!_eventEntries.TryGetValue(rule, out var entries))
            return;

        if (status == AnnouncementJournalEntryStatus.Completed)
            _eventEntries.Remove(rule);

        foreach (var record in entries)
        {
            var old = record.Entry;
            if (old.Status == status)
                continue;

            record.Entry = new AnnouncementJournalEntry(old.Id, old.Time, old.Sender, old.Title, old.Text, old.Accent, status);
            MarkDirty(record);
        }
    }

    private void OnEventStarted(ref GameRuleStartedEvent args) =>
        SetEventStatus(args.Rule.Owner, AnnouncementJournalEntryStatus.Active);

    private void OnEventEnded(ref GameRuleEndedEvent args) =>
        SetEventStatus(args.Rule, AnnouncementJournalEntryStatus.Completed);

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _publicHistory.Clear();
        _privateHistory.Clear();
        _eventEntries.Clear();
        _usedIds.Clear();
        _dirtyAccounts.Clear();
        _order = 0;
        _dirtyPublic = true;
    }

    private bool CanRead(EntityUid journal, EntityUid user)
    {
        return !TerminatingOrDeleted(journal) && TryComp<ActorComponent>(user, out var actor) &&
            actor.PlayerSession.AttachedEntity == user && _hands.IsHolding(user, journal) &&
            _containers.TryGetContainingContainer(journal, out var container) && container.Owner == user &&
            _actions.CanInteract(user, journal);
    }

    private bool Toggle(EntityUid journal, EntityUid user)
    {
        return CanRead(journal, user) && _ui.TryToggleUi(journal, AnnouncementJournalUiKey.Key, user);
    }

    private void OnUse(EntityUid uid, AnnouncementJournalComponent component, UseInHandEvent args)
    {
        if (!args.Handled && Toggle(uid, args.User))
            args.Handled = true;
    }

    private void OnActivate(EntityUid uid, AnnouncementJournalComponent component, ActivateInWorldEvent args)
    {
        if (!args.Handled && Toggle(uid, args.User))
            args.Handled = true;
    }

    private void OnUnequipped(EntityUid uid, AnnouncementJournalComponent component, GotUnequippedHandEvent args)
    {
        _ui.CloseUi(uid, AnnouncementJournalUiKey.Key, args.User);
    }

    private void OnAttempt(Entity<AnnouncementJournalComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (Equals(args.UiKey, AnnouncementJournalUiKey.Key) && !CanRead(ent.Owner, args.Actor))
            args.Cancel();
    }

    private void OnOpened(EntityUid uid, AnnouncementJournalComponent component, BoundUIOpenedEvent args)
    {
        if (!Equals(args.UiKey, AnnouncementJournalUiKey.Key))
            return;

        if (!CanRead(uid, args.Actor))
        {
            _ui.CloseUi(uid, AnnouncementJournalUiKey.Key, args.Actor);
            return;
        }

        _openViews.Add((uid, args.Actor));
    }

    private void OnClosed(EntityUid uid, AnnouncementJournalComponent component, BoundUIClosedEvent args)
    {
        if (Equals(args.UiKey, AnnouncementJournalUiKey.Key))
            _openViews.Remove((uid, args.Actor));
    }

    private void OnRequest(EntityUid uid, AnnouncementJournalComponent component, AnnouncementJournalRequestMessage args)
    {
        if (_ui.IsUiOpen(uid, AnnouncementJournalUiKey.Key, args.Actor) && CanRead(uid, args.Actor) &&
            TryComp<ActorComponent>(args.Actor, out var actor))
            SendSnapshot(uid, args.Actor, actor.PlayerSession.UserId);
    }

    private void SendSnapshot(EntityUid journal, EntityUid viewer, NetUserId userId)
    {
        IEnumerable<StoredAnnouncement> visible = _publicHistory;
        if (_privateHistory.TryGetValue(userId, out var account))
            visible = visible.Concat(account.Entries);

        var entries = visible.OrderByDescending(record => record.Entry.Status == AnnouncementJournalEntryStatus.Active)
            .ThenByDescending(record => record.Order)
            .Take(EntryLimit)
            .OrderBy(record => record.Order)
            .Select(record => record.Entry).ToList();
        _ui.ServerSendUiMessage(journal, AnnouncementJournalUiKey.Key, new AnnouncementJournalStateMessage(entries), viewer);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_openViews.Count == 0)
        {
            _dirtyPublic = false;
            _dirtyAccounts.Clear();
            return;
        }

        foreach (var (journal, viewer) in _openViews.ToArray())
        {
            if (!_ui.IsUiOpen(journal, AnnouncementJournalUiKey.Key, viewer) || !CanRead(journal, viewer) ||
                !TryComp<ActorComponent>(viewer, out var actor))
            {
                _openViews.Remove((journal, viewer));
                _ui.CloseUi(journal, AnnouncementJournalUiKey.Key, viewer);
                continue;
            }

            var account = actor.PlayerSession.UserId;
            if (_dirtyPublic || _dirtyAccounts.Contains(account))
                SendSnapshot(journal, viewer, account);
        }

        _dirtyPublic = false;
        _dirtyAccounts.Clear();
    }
}
