using Content.Client._BlackM.Kovak;

namespace Content.Client.Lobby;

public sealed partial class LobbyUIController
{
    private KovakScenarioSystem? _kovakLobbyScenario;

    private void BeginKovakScenarioRefresh()
    {
        EndKovakScenarioRefresh();
        if (!EntityManager.TrySystem<KovakScenarioSystem>(out var scenario))
            return;

        _kovakLobbyScenario = scenario;
        _kovakLobbyScenario.ScenarioChanged += RefreshKovakScenario;
    }

    private void EndKovakScenarioRefresh()
    {
        if (_kovakLobbyScenario != null)
            _kovakLobbyScenario.ScenarioChanged -= RefreshKovakScenario;
        _kovakLobbyScenario = null;
    }

    private void RefreshKovakScenario()
    {
        _profileEditor?.RefreshKovakScenario();
        _characterSetup?.ReloadCharacterPickers();
        PreviewPanel?.RefreshKovakScenario();
    }
}
