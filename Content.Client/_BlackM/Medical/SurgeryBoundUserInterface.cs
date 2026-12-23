using Content.Shared._BlackM.Medical;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._BlackM.Medical;

[UsedImplicitly]
public sealed class SurgeryBoundUserInterface : BoundUserInterface
{
    private SurgeryWindow? _window;

    public SurgeryBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<SurgeryWindow>();
        _window.ActionRequested += message => SendMessage(message);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is SurgeryUiState operation)
            _window?.UpdateState(operation);
    }
}
