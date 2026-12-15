using Content.Server.Communications;

namespace Content.Server._BlackM.Communications;

public sealed partial class BlackMCommunicationsConsoleSystem : EntitySystem
{
    [SubscribeLocalEvent]
    private void OnCallAttempt(ref CommunicationConsoleCallShuttleAttemptEvent ev)
    {
        ev.Cancelled = true;
    }
}
