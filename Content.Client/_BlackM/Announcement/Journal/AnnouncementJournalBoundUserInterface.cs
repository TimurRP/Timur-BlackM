using Content.Shared._BlackM.Announcement;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._BlackM.Announcement;

[UsedImplicitly]
public sealed class AnnouncementJournalBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private AnnouncementJournalWindow? _window;
    private AnnouncementJournalReadSystem? _read;
    private EntityUid? _actor;

    protected override void Open()
    {
        base.Open();
        _actor = PlayerManager.LocalEntity;
        _read = EntMan.System<AnnouncementJournalReadSystem>();
        _window = this.CreateWindow<AnnouncementJournalWindow>();
        _window.EntryRead += OnEntryRead;
        SendMessage(new AnnouncementJournalRequestMessage());
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is AnnouncementJournalStateMessage state &&
            _actor is { } actor && ValidWindow(actor) && _window is { } window && _read is { } read)
        {
            window.SetEntries(state.Entries, read.ReadEntries);
        }
    }

    private bool ValidWindow(EntityUid actor)
        => IsOpened && _window is { Disposed: false } && PlayerManager.LocalEntity == actor &&
           UiSystem.IsUiOpen(Owner, UiKey, actor);

    private void OnEntryRead(long id)
    {
        if (_actor is { } actor && ValidWindow(actor))
            _read?.MarkRead(id);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _window is { } window)
        {
            window.EntryRead -= OnEntryRead;
            _window = null;
        }

        base.Dispose(disposing);
    }
}
