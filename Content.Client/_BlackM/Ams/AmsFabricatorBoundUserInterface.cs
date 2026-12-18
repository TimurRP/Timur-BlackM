using Content.Shared.Lathe;
using Robust.Client.UserInterface;

namespace Content.Client._BlackM.Ams;

public sealed class AmsFabricatorBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private AmsFabricatorWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindowCenteredRight<AmsFabricatorWindow>();
        _window.SetEntity(Owner);
        _window.Request += SendMessage;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is LatheUpdateState lathe)
            _window?.UpdateState(lathe);
    }
}
