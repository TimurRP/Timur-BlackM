using Content.Client.Eui;
using Content.Shared._BlackM.CustomHair;
using Content.Shared.Eui;
using JetBrains.Annotations;

namespace Content.Client._BlackM.CustomHair;

[UsedImplicitly]
public sealed partial class HairModerationEui : BaseEui
{
    private readonly HairModerationWindow _window = new();
    private bool _closed;

    public HairModerationEui()
    {
        _window.Requested += OnRequest;
        _window.OnClose += OnClose;
    }

    public override void Opened() => _window.OpenCentered();

    public override void HandleState(EuiStateBase state)
    {
        if (!_closed && state is HairModerationState moderation)
            _window.Apply(moderation);
    }

    private void OnRequest(HairModerationRequest request)
    {
        if (!_closed)
            SendMessage(request);
    }

    private void OnClose()
    {
        if (_closed)
            return;
        Cleanup();
        SendMessage(new CloseEuiMessage());
    }

    public override void Closed()
    {
        Cleanup();
        _window.Close();
    }

    private void Cleanup()
    {
        if (_closed)
            return;
        _closed = true;
        _window.Requested -= OnRequest;
        _window.OnClose -= OnClose;
        _window.Reset();
    }
}
