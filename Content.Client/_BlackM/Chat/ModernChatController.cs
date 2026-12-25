using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Gameplay;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Chat;

public sealed partial class ModernChatController : UIController
{
    [Dependency] private IConfigurationManager _config = default!;

    private ModernChatHost? _host;

    public override void Initialize()
    {
        UIManager.GetUIController<GameplayStateLoadController>().OnScreenUnload += RemoveHost;
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        if (UIManager.ActiveScreen is not InGameScreen screen || !_config.GetCVar(ChatCVars.Modern))
        {
            RemoveHost();
            return;
        }

        if (_host == null && screen.ChatBox.Main)
            _host = new ModernChatHost(screen, screen.ChatBox, _config);

        _host?.Update(args.DeltaSeconds);
    }

    private void RemoveHost()
    {
        _host?.Dispose();
        _host = null;
    }
}
