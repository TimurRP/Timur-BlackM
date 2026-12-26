using System.Text;
using Content.Server._BlackM.Radio;
using Content.Shared._BlackM.CCVar;
using Content.Shared.Chat;
using Robust.Shared.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Random;
using Content.Shared.Radio;
using Robust.Shared.Utility;

namespace Content.Server.Radio.EntitySystems;

public sealed partial class RadioSystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private RadioSfxSystem _radioSfx = default!;

    private const string StaticChars = "#%&*@~";

    private void DeliverIntrinsicRadioChat(EntityUid recipient, ICommonSession session, EntityUid radioSource, MsgChatMessage packet)
    {
        if (!EntityManager.System<DepartmentRadioSystem>().QueueIntrinsicCopy(recipient, session, radioSource, packet))
            _netMan.ServerSendMessage(packet, session.Channel);
    }

    private string GetRadioName(string name, EntityUid speaker, RadioChannelPrototype channel, out string? voiceOverride)
    {
        voiceOverride = EntityManager.System<DepartmentRadioSystem>().GetPendingCallsign(speaker, channel);
        if (voiceOverride != null)
            return FormattedMessage.EscapeText(voiceOverride);

        if (_cfg.GetCVar(BlackMCVars.RadioHideNames))
        {
            voiceOverride = Loc.GetString("blackm-radio-unknown-voice");
            return FormattedMessage.EscapeText(voiceOverride);
        }

        return _chat.ChatNameLinks
            ? $"[textlink=\"{FormattedMessage.EscapeStringParameter(name)}\" entity=\"{GetNetEntity(speaker)}\" color=\"{channel.Color.ToHex()}\"]"
            : FormattedMessage.EscapeText(name);
    }

    private bool TryDistortMessage(string message, out string result)
    {
        result = message;

        var chance = Math.Clamp(_cfg.GetCVar(BlackMCVars.RadioDistortionChance), 0f, 1f);
        if (chance <= 0f || message.Length < 4 || !_random.Prob(chance))
            return false;

        var strength = _random.NextFloat(0.08f, 0.25f);
        var sb = new StringBuilder(message.Length);

        foreach (var c in message)
        {
            if (char.IsLetterOrDigit(c) && _random.Prob(strength))
                sb.Append(StaticChars[_random.Next(StaticChars.Length)]);
            else
                sb.Append(c);
        }

        if (_random.Prob(0.25f) && sb.Length > 8)
        {
            var cut = (int) (sb.Length * _random.NextFloat(0.6f, 0.9f));
            if (char.IsLowSurrogate(sb[cut]))
                cut--;

            sb.Length = cut;
            sb.Append("-");
        }

        var garbled = sb.ToString();
        if (garbled == message)
            return false;

        result = garbled;
        return true;
    }
}
