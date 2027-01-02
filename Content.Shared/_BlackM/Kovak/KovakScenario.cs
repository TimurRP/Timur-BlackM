using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.Kovak;

[Serializable, NetSerializable]
public enum KovakScenario : byte
{
    Pending,
    Default,
    Canonical
}

[Serializable, NetSerializable]
public sealed class KovakScenarioStateEvent : EntityEventArgs
{
    public readonly int RoundId;
    public readonly KovakScenario Scenario;

    public KovakScenarioStateEvent(int roundId, KovakScenario scenario)
    {
        RoundId = roundId;
        Scenario = scenario;
    }
}
