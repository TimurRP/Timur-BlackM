using Content.Server.EUI;
using Content.Shared._BlackM.Medical;
using Content.Shared.Eui;

namespace Content.Server._BlackM.Headcrab;

public sealed class HeadcrabRescueEui(HeadcrabSystem system, long serial, HeadcrabRescuePhase phase) : BaseEui
{
    private HeadcrabRescuePhase _phase = phase;
    public bool ClosedForSession { get; private set; }

    public override void Opened()
    {
        base.Opened();
        StateDirty();
    }

    public override EuiStateBase GetNewState() => new HeadcrabRescueEuiState(_phase);

    public void SetPhase(HeadcrabRescuePhase value)
    {
        if (ClosedForSession || _phase == value)
            return;

        _phase = value;
        StateDirty();
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        if (msg is HeadcrabRescueDeclineMessage)
        {
            if (!ClosedForSession)
            {
                system.TryDeclineCapturedOwner(Player, serial);
                StateDirty();
            }
            return;
        }

        base.HandleMessage(msg);
    }

    public override void Closed()
    {
        ClosedForSession = true;
        base.Closed();
    }
}
