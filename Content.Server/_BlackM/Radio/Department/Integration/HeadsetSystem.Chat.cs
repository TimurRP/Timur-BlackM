using Content.Server._BlackM.Radio;
using Content.Shared.Chat;
using Robust.Shared.Player;

namespace Content.Server.Radio.EntitySystems;

public sealed partial class HeadsetSystem
{
    private void DeliverHeadsetChat(EntityUid recipient, ICommonSession session, MsgChatMessage packet)
    {
        if (!EntityManager.System<DepartmentRadioSystem>().QueueHeadsetCopy(recipient, session, packet))
            _netMan.ServerSendMessage(packet, session.Channel);
    }
}
