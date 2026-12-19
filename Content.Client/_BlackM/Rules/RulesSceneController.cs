using Content.Client.Administration.Managers;
using Content.Shared._BlackM.Rules;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Robust.Client.Console;
using Robust.Client.Audio;
using Robust.Client.ResourceManagement;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Audio.Sources;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Rules;

public sealed partial class BlackMRulesSceneController : UIController
{
    [Dependency] private IStateManager _states = default!;
    [Dependency] private IAudioManager _audio = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IClientAdminManager _admins = default!;
    [Dependency] private IClientConsoleHost _console = default!;
    [Dependency] private INetManager _net = default!;

    private const string AdminShortcut = "fuckrules";
    private bool _shortcutRegistered;

    private static readonly ResPath BackgroundTrack = new("/Audio/_BlackM/RulesBriefing/rules_background.ogg");
    private const float BackgroundGain = 0.34f;
    private IAudioSource? _music;

    internal BlackMRulesPopup? Briefing { get; private set; }
    private Type? _nextState;

    public bool IsOpen => Briefing != null;

    public override void Initialize()
    {
        base.Initialize();
        _config.OnValueChanged(CCVars.LobbyMusicEnabled, _ => SyncMusic());
        _config.OnValueChanged(CCVars.LobbyMusicVolume, _ => SyncMusic());
    }

    internal void InitializeAdminShortcut(Action onSkipped)
    {
        _net.RegisterNetMessage<MsgBlackMAdminRulesSkipRequested>();
        _net.RegisterNetMessage<MsgBlackMAdminRulesSkipped>(_ => onSkipped());
        _admins.AdminStatusUpdated += RefreshAdminShortcut;
        _net.Disconnect += (_, _) => SetAdminShortcut(false);
        RefreshAdminShortcut();
    }

    private void RefreshAdminShortcut() =>
        SetAdminShortcut(_net.IsConnected && _admins.HasFlag(AdminFlags.Admin));

    private void SetAdminShortcut(bool available)
    {
        if (_shortcutRegistered == available)
            return;

        _shortcutRegistered = available;
        if (available)
        {
            _console.RegisterCommand(AdminShortcut, Loc.GetString("cmd-fuckrules-desc"),
                Loc.GetString("cmd-fuckrules-help"), (shell, _, args) =>
                {
                    if (args.Length != 0)
                    {
                        shell.WriteError(Loc.GetString("cmd-fuckrules-help"));
                        return;
                    }

                    if (_net.IsConnected && _admins.HasFlag(AdminFlags.Admin))
                        _net.ClientSendMessage(new MsgBlackMAdminRulesSkipRequested());
                });
        }
        else
        {
            _console.UnregisterCommand(AdminShortcut);
        }
    }

    public void Open(float time, Action quit, Action<bool> accept)
    {
        if (IsOpen)
            return;

        _nextState = _states.CurrentState.GetType();
        var briefing = new BlackMRulesPopup(time);
        briefing.OnQuitPressed += () =>
        {
            StopMusic();
            quit();
        };
        briefing.OnAcceptPressed += accept;

        Briefing = briefing;
        _states.RequestStateChange<BlackMRulesState>();
        SyncMusic();
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        if (Briefing is { ReadyToClose: true })
            Close(continueToServer: true);
    }

    private void SyncMusic()
    {
        if (!IsOpen || _states.CurrentState is not BlackMRulesState || !_config.GetCVar(CCVars.LobbyMusicEnabled))
        {
            StopMusic();
            return;
        }

        var slider = _config.GetCVar(CCVars.LobbyMusicVolume);
        var gain = BackgroundGain * (float.IsFinite(slider) ? Math.Max(0f, slider) : 0f);
        if (_music != null)
        {
            _music.Gain = gain;
            return;
        }

        if (!_resources.TryGetResource<AudioResource>(BackgroundTrack, out var track))
        {
            Log.Warning("Black Mesa rules background audio is unavailable.");
            return;
        }
        var source = _audio.CreateAudioSource(track);
        if (source == null)
            return;

        source.Global = true;
        source.Looping = true;
        source.Gain = gain;
        source.Playing = true;
        _music = source;
        Log.Debug($"Rules background started: loop={source.Looping}, playing={source.Playing}, gain={gain}.");
    }

    internal void StopMusic()
    {
        if (_music is not { } source)
            return;

        _music = null;
        source.Playing = false;
        source.Dispose();
        Log.Debug("Rules background stopped and disposed.");
    }

    public bool DeferStateChange(Type state)
    {
        if (!IsOpen)
            return false;

        _nextState = state;
        return true;
    }

    public void Close(bool continueToServer)
    {
        if (continueToServer && Briefing is { IsAnimatingClose: true })
            return;

        StopMusic();
        if (Briefing == null)
            return;

        Briefing.Orphan();
        Briefing = null;
        var next = _nextState;
        _nextState = null;

        if (continueToServer && next != null && _states.CurrentState is BlackMRulesState)
            _states.RequestStateChange(next);
    }
}

public sealed class BlackMRulesState : State
{
    protected override Type? LinkedScreenType => typeof(BlackMRulesScreen);

    protected override void Startup()
    {
    }

    protected override void Shutdown()
    {
    }
}

public sealed class BlackMRulesScreen : UIScreen
{
    private BlackMRulesPopup? _briefing;

    protected override void OnLoaded()
    {
        base.OnLoaded();
        _briefing = UserInterfaceManager.GetUIController<BlackMRulesSceneController>().Briefing;
        if (_briefing == null)
            return;

        AddChild(_briefing);
        SetAnchorPreset(_briefing, LayoutPreset.Wide);
    }

    protected override void OnUnloaded()
    {
        UserInterfaceManager.GetUIController<BlackMRulesSceneController>().StopMusic();
        _briefing?.Orphan();
        _briefing = null;
        base.OnUnloaded();
    }
}
