using Content.Shared._BlackM.Kovak;
using Content.Shared.GameTicking;

namespace Content.Client._BlackM.Kovak;

public sealed partial class KovakScenarioSystem : EntitySystem
{
    public KovakScenario Scenario { get; private set; } = KovakScenario.Pending;
    public bool IsCanonical => Scenario == KovakScenario.Canonical;
    public int RoundId { get; private set; } = -1;
    public event Action? ScenarioChanged;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<KovakScenarioStateEvent>(OnScenarioState);
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(OnCleanup);
    }

    private void OnScenarioState(KovakScenarioStateEvent ev)
    {
        SetState(ev.RoundId, ev.Scenario);
    }

    private void OnCleanup(RoundRestartCleanupEvent ev)
    {
        SetState(-1, KovakScenario.Pending);
    }

    private void SetState(int roundId, KovakScenario scenario)
    {
        if (RoundId == roundId && Scenario == scenario)
            return;

        RoundId = roundId;
        Scenario = scenario;
        ScenarioChanged?.Invoke();
    }
}
