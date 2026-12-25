using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.Announcement;

[RegisterComponent]
public sealed partial class AnnouncementJournalComponent : Component;

[Serializable, NetSerializable]
public enum AnnouncementJournalUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum AnnouncementJournalEntryStatus : byte
{
    Announcement,
    Active,
    Completed,
}

[Serializable, NetSerializable]
public sealed class AnnouncementJournalEntry(
    long id,
    TimeSpan time,
    string sender,
    string title,
    string text,
    Color accent,
    AnnouncementJournalEntryStatus status)
{
    public readonly long Id = id;
    public readonly TimeSpan Time = time;
    public readonly string Sender = sender;
    public readonly string Title = title;
    public readonly string Text = text;
    public readonly Color Accent = accent;
    public readonly AnnouncementJournalEntryStatus Status = status;
}

[Serializable, NetSerializable]
public sealed class AnnouncementJournalRequestMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class AnnouncementJournalStateMessage(List<AnnouncementJournalEntry> entries) : BoundUserInterfaceMessage
{
    public readonly List<AnnouncementJournalEntry> Entries = entries;
}
