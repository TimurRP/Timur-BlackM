using Content.Shared.Chat;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._BlackM.Radio;

public sealed partial class DepartmentRadioSystem
{
    [Dependency] private INetManager _headsetChatNet = default!;

    private readonly Dictionary<MsgChatMessage, RadioChatDispatch> _headsetChatDispatches = new();

    private sealed class RadioChatDispatch
    {
        public readonly Dictionary<ICommonSession, EntityUid> HeadsetRecipients = new();
        public readonly HashSet<ICommonSession> HandheldRecipients = new();
    }

    private RadioChatDispatch GetHeadsetDispatch(MsgChatMessage packet)
    {
        if (!_headsetChatDispatches.TryGetValue(packet, out var dispatch))
            _headsetChatDispatches.Add(packet, dispatch = new RadioChatDispatch());

        return dispatch;
    }

    internal bool QueueHeadsetCopy(EntityUid recipient, ICommonSession session, MsgChatMessage packet)
    {
        if (_devices.Count == 0 || packet.Message.Channel != ChatChannel.Radio)
            return false;

        GetHeadsetDispatch(packet).HeadsetRecipients.TryAdd(session, recipient);
        return true;
    }

    private bool MarkHandheldDelivery(MsgChatMessage packet, ICommonSession session)
    {
        return GetHeadsetDispatch(packet).HandheldRecipients.Add(session);
    }

    private void FlushHeadsetCopies()
    {
        foreach (var (packet, dispatch) in _headsetChatDispatches)
        {
            foreach (var (session, recipient) in dispatch.HeadsetRecipients)
            {
                if (session.AttachedEntity == recipient && !dispatch.HandheldRecipients.Contains(session))
                    _headsetChatNet.ServerSendMessage(packet, session.Channel);
            }
        }

        _headsetChatDispatches.Clear();
    }
}
