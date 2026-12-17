using Content.Shared._BlackM.Fabricator;
using Robust.Client.UserInterface;

namespace Content.Client._BlackM.Fabricator;

public sealed class BlackMFabricatorBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private BlackMFabricatorWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<BlackMFabricatorWindow>();
        _window.Request += (action, recipe) => SendMessage(new BlackMFabricatorMessage(action, recipe));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is BlackMFabricatorState data)
            _window?.Refresh(data);
    }
}
