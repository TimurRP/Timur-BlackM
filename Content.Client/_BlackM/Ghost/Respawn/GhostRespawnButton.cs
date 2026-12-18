using Content.Shared._BlackM.Ghost.Respawn;
using Robust.Client.Player;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Ghost.Respawn;

public sealed partial class GhostRespawnButton : Button
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IEntityNetworkManager _network = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IGameTiming _timing = default!;

    private int? _previousSeconds;

    public GhostRespawnButton()
    {
        IoCManager.InjectDependencies(this);
        Disabled = true;
        Text = Loc.GetString("ghost-gui-respawn-unavailable");
        OnPressed += _ => _network.SendSystemNetworkMessage(new GhostRespawnRequestEvent());
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var deadline = _entities.GetComponentOrNull<GhostRespawnComponent>(_players.LocalEntity)?.AvailableAt;
        UpdateCountdown(deadline - _timing.CurTime);
    }

    public void UpdateCountdown(TimeSpan? remaining)
    {
        int? seconds = remaining is { } time ? (int) Math.Ceiling(Math.Max(0, time.TotalSeconds)) : null;
        if (_previousSeconds == seconds)
            return;

        _previousSeconds = seconds;
        Disabled = seconds != 0;
        Text = seconds is { } value
            ? Loc.GetString("ghost-gui-respawn-button", ("time", $"{value / 60:00}:{value % 60:00}"))
            : Loc.GetString("ghost-gui-respawn-unavailable");
    }
}
