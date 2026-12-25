using Content.Shared._BlackM.Radio;
using Robust.Client.UserInterface;

namespace Content.Client._BlackM.Radio;

public sealed class DepartmentRadioBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private DepartmentRadioWindow? _window;
    private DepartmentRadioBootstrapSystem? _bootstrap;
    private NetEntity? _radio;
    private EntityUid? _actor;
    private bool _hasState;
    private bool _requestedState;
    private float _fallbackRemaining = .4f;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DepartmentRadioWindow>();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.Transmit += (channel, text) => SendMessage(new DepartmentRadioSendMessage(channel, text));
        _window.SetCallsign += callsign => SendMessage(new DepartmentRadioSetCallsignMessage(callsign));
        _window.SetPinned += pinned => SendMessage(new DepartmentRadioSetPinnedMessage(pinned));
        _bootstrap = EntMan.System<DepartmentRadioBootstrapSystem>();
        _radio = EntMan.GetNetEntity(Owner);
        _actor = PlayerManager.LocalEntity;

        if (_actor is not { } actor || _radio is not { } radio || !ValidNativeWindow(actor))
            return;

        if (_bootstrap.Take(radio, actor) is { } state)
            ApplyState(state);
        else if (_bootstrap.NeedsFreshRequest(radio))
            RequestState();
        else
            _window.InitialStateWait += WaitForState;
    }

    internal void ApplyInitialState(EntityUid actor, DepartmentRadioState state)
    {
        if (!_hasState && ValidNativeWindow(actor))
            ApplyState(state);
    }

    private bool ValidNativeWindow(EntityUid actor)
        => IsOpened && _window is { Disposed: false } && _actor == actor && PlayerManager.LocalEntity == actor &&
           UiSystem.IsUiOpen(Owner, UiKey, actor);

    private void WaitForState(float delta)
    {
        if (_actor is not { } actor || !ValidNativeWindow(actor))
        {
            StopWaiting();
            return;
        }

        _fallbackRemaining -= delta;
        if (_fallbackRemaining <= 0)
            RequestState();
    }

    private void RequestState()
    {
        StopWaiting();
        if (_hasState || _requestedState)
            return;

        _requestedState = true;
        SendMessage(new DepartmentRadioRequestStateMessage());
    }

    private void StopWaiting()
    {
        if (_window != null)
            _window.InitialStateWait -= WaitForState;
    }

    private void ApplyState(DepartmentRadioState radio)
    {
        _hasState = true;
        StopWaiting();
        if (_radio is { } net)
            _bootstrap?.ObserveState(net);
        _window?.UpdateRadio(radio);
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (_actor is not { } actor || !ValidNativeWindow(actor))
            return;

        if (message is DepartmentRadioState radio)
            ApplyState(radio);
        else if (message is DepartmentRadioCallsignFeedbackMessage feedback)
            _window?.UpdateCallsignStatus(feedback.Status);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopWaiting();
            if (_radio is { } radio && _actor is { } actor && PlayerManager.LocalEntity == actor)
                _bootstrap?.MarkClosed(radio, _hasState);
        }
        base.Dispose(disposing);
    }
}
