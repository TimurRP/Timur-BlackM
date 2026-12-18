using System.Threading;
using Content.Shared._BlackM.CCVar;
using Content.Shared._BlackM.DiscordAuth;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Client._BlackM.DiscordAuth;

public sealed partial class DiscordAuthManager
{
    [Dependency] private IClientNetManager _netManager = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    public string LinkCode { get; private set; } = string.Empty;
    public bool IsOptional { get; private set; }
    public event Action? DataUpdated;

    private DiscordAuthWindow? _window;
    private CancellationTokenSource? _checkCancel;

    public void Initialize()
    {
        _netManager.RegisterNetMessage<MsgDiscordAuthCheck>();
        _netManager.RegisterNetMessage<MsgDiscordAuthByPass>();
        _netManager.RegisterNetMessage<MsgDiscordAuthRequired>(OnDiscordAuthRequired);
        _netManager.RegisterNetMessage<MsgDiscordAuthVerified>(OnDiscordAuthVerified);
        _cfg.OnValueChanged(BlackMCVars.DiscordAuthIsOptional, value =>
        {
            IsOptional = value;
            DataUpdated?.Invoke();
        }, true);
        _netManager.Disconnect += OnDisconnected;
    }

    private void OnDisconnected(object? sender, NetDisconnectedArgs args) => Reset();
    private void OnDiscordAuthVerified(MsgDiscordAuthVerified message) => Reset();

    private void OnDiscordAuthRequired(MsgDiscordAuthRequired message)
    {
        LinkCode = message.LinkCode;
        DataUpdated?.Invoke();

        if (message.ShowWindow)
            OpenWindow();
    }

    private void OpenWindow()
    {
        if (_window == null)
        {
            _window = new DiscordAuthWindow();
            _window.OnClose += StopChecking;
        }

        _window.OpenCentered();
        _window.MoveToFront();

        if (_checkCancel == null)
        {
            _checkCancel = new CancellationTokenSource();
            SendCheck();
            Timer.SpawnRepeating(TimeSpan.FromSeconds(5), SendCheck, _checkCancel.Token);
        }
    }

    private void StopChecking()
    {
        _checkCancel?.Cancel();
        _checkCancel?.Dispose();
        _checkCancel = null;
    }

    private void Reset()
    {
        LinkCode = string.Empty;
        StopChecking();

        if (_window == null)
            return;

        _window.OnClose -= StopChecking;
        _window.Close();
        _window = null;
    }

    private void SendCheck()
    {
        if (_netManager.IsConnected)
            _netManager.ClientSendMessage(new MsgDiscordAuthCheck());
    }

    public void ByPass()
    {
        if (IsOptional && _netManager.IsConnected)
            _netManager.ClientSendMessage(new MsgDiscordAuthByPass());
    }
}
