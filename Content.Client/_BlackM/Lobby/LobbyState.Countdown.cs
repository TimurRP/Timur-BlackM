using Content.Client._BlackM.Lobby.Terminal;

namespace Content.Client.Lobby;

public sealed partial class LobbyState
{
    private const string RoundStartCountdownSound = "/Audio/_BlackM/Announcements/HL1Countdown/round_countdown.ogg";
    private TimeSpan? _countdownPlayedFor;

    private void UpdateRoundCountdown()
    {
        if (_gameTicker.IsGameStarted)
        {
            _countdownPlayedFor = null;
            return;
        }

        var start = _gameTicker.StartTime;
        if (_gameTicker.Paused || _countdownPlayedFor == start)
            return;

        if ((start - _gameTiming.CurTime).TotalSeconds is > 0 and <= 12)
        {
            TerminalSounds.Play(RoundStartCountdownSound, -8f, 0f, 0);
            _countdownPlayedFor = start;
        }
    }
}
