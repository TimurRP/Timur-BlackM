using Content.Shared.Administration;
using Content.Shared.Chat;
using Content.Shared.Radio.Components;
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
        public readonly Dictionary<ICommonSession, EntityUid> IntrinsicRecipients = new();
        public readonly HashSet<ICommonSession> HandheldRecipients = new();
        public readonly HashSet<ICommonSession> MonitorRecipients = new();
    }

    private RadioChatDispatch GetHeadsetDispatch(MsgChatMessage packet)
    {
        if (!_headsetChatDispatches.TryGetValue(packet, out var dispatch))
            _headsetChatDispatches.Add(packet, dispatch = new RadioChatDispatch());

        return dispatch;
    }

    internal bool QueueHeadsetCopy(EntityUid recipient, ICommonSession session, MsgChatMessage packet)
    {
        if (WasMonitored(packet, session))
            return true;

        if (_devices.Count == 0 || packet.Message.Channel != ChatChannel.Radio)
            return false;

        GetHeadsetDispatch(packet).HeadsetRecipients.TryAdd(session, recipient);
        return true;
    }

    internal bool QueueIntrinsicCopy(EntityUid recipient, ICommonSession session, EntityUid radioSource, MsgChatMessage packet)
    {
        if (WasMonitored(packet, session))
            return true;

        // The department receiver that emits a headset monitor may run after the intrinsic receiver.
        if (_devices.Count == 0 || !HasComp<HeadsetComponent>(radioSource) ||
            !_radioAdmins.HasAdminFlag(session, AdminFlags.Adminchat))
            return false;

        GetHeadsetDispatch(packet).IntrinsicRecipients.TryAdd(session, recipient);
        return true;
    }

    private bool WasMonitored(MsgChatMessage packet, ICommonSession session)
    {
        return _headsetChatDispatches.TryGetValue(packet, out var dispatch) &&
            dispatch.MonitorRecipients.Contains(session);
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
                if (session.AttachedEntity == recipient && !dispatch.HandheldRecipients.Contains(session) &&
                    !dispatch.MonitorRecipients.Contains(session))
                    _headsetChatNet.ServerSendMessage(packet, session.Channel);
            }

            foreach (var (session, recipient) in dispatch.IntrinsicRecipients)
            {
                if (session.AttachedEntity == recipient && !dispatch.MonitorRecipients.Contains(session))
                    _headsetChatNet.ServerSendMessage(packet, session.Channel);
            }
        }

        _headsetChatDispatches.Clear();
    }
}
