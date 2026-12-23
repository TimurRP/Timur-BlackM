using Content.Client.Gameplay;
using Content.Client.Lobby;
using Content.Client.Players.PlayTimeTracking;
using Content.Client.UserInterface.Systems.Guidebook;
using Content.Client.UserInterface.Systems.Info;
using Content.Client.UserInterface.Systems.MenuBar.Widgets;
using Content.Shared._BlackM.Guidebook;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Guidebook;

public sealed partial class FieldManualController : UIController, IOnStateExited<LobbyState>, IOnStateExited<GameplayState>
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IStateManager _states = default!;
    [Dependency] private JobRequirementsManager _playtime = default!;

    private static readonly TimeSpan NewPlayerLimit = TimeSpan.FromMinutes(60);
    private FieldManualWindow? _window;
    private bool _autoPending;

    public void QueueAutoOpen()
    {
        _autoPending = _states.CurrentState is LobbyState;
    }

    public void Toggle()
    {
        if (UIManager.GetUIController<InfoUIController>().HasOpenRulesPrompt)
            return;

        if (_states.CurrentState is not (LobbyState or GameplayState))
            return;

        if (_window?.IsOpen == true)
        {
            UIManager.ClickSound();
            Close();
            return;
        }

        Open();
    }

    public void Close()
    {
        _window?.Close();
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!_autoPending)
            return;

        if (_states.CurrentState is not LobbyState)
        {
            _autoPending = false;
            return;
        }

        if (!_playtime.HasReceivedPlaytime || _players.LocalSession is not { } session)
            return;

        var info = UIManager.GetUIController<InfoUIController>();
        if (!info.RulesInformationReceived || info.HasOpenRulesPrompt)
            return;

        _autoPending = false;
        if (_playtime.FetchOverallPlaytime() < NewPlayerLimit && !HasSeen(session.UserId.ToString()))
            Open();
    }

    private void Open()
    {
        _autoPending = false;
        UIManager.GetUIController<GuidebookUIController>().CloseGuidebook();

        if (_window == null)
        {
            _window = UIManager.CreateWindow<FieldManualWindow>();
            _window.OnClose += () => SyncButton(false);
        }

        if (!_window.IsOpen)
            _window.OpenCentered();

        _window.MoveToFront();
        SyncButton(true);

        if (_players.LocalSession is { } session)
            SaveSeen(session.UserId.ToString());
    }

    private void SyncButton(bool open)
    {
        if (UIManager.GetActiveUIWidgetOrNull<GameTopMenuBar>()?.GuidebookButton is { } button)
            button.Pressed = open;
    }

    private bool HasSeen(string id)
    {
        var saved = _config.GetCVar(FieldManualCVars.SeenProfiles);
        return Array.IndexOf(saved.Split(',', StringSplitOptions.RemoveEmptyEntries), id) >= 0;
    }

    private void SaveSeen(string id)
    {
        if (HasSeen(id))
            return;

        var saved = _config.GetCVar(FieldManualCVars.SeenProfiles);
        _config.SetCVar(FieldManualCVars.SeenProfiles, saved.Length == 0 ? id : $"{saved},{id}");
        _config.SaveToFile();
    }

    public void OnStateExited(LobbyState state)
    {
        _autoPending = false;
        Close();
    }

    public void OnStateExited(GameplayState state)
    {
        _autoPending = false;
        Close();
    }
}
