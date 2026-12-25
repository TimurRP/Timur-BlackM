using Content.Shared._BlackM.EngineeringBreakdown;
using Robust.Client.Player;

namespace Content.Client._BlackM.EngineeringBreakdown;

public sealed partial class RepairNavigatorSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;

    private RepairMapWindow? _window;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<OpenRepairMapMessage>(OnOpenMap);
        SubscribeLocalEvent<RepairNavigatorComponent, ComponentShutdown>(OnMapLost);
        _player.LocalPlayerDetached += OnDetached;
    }

    private void OnOpenMap(OpenRepairMapMessage msg)
    {
        if (_player.LocalEntity is not { } user || !HasComp<RepairNavigatorComponent>(user))
            return;

        if (_window is { IsOpen: true })
        {
            _window.Close();
            return;
        }

        _window ??= new RepairMapWindow();
        _window.OpenCentered();
    }

    private void OnMapLost(Entity<RepairNavigatorComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Owner == _player.LocalEntity)
            _window?.Close();
    }

    private void OnDetached(EntityUid uid) => _window?.Close();

    public override void Shutdown()
    {
        _player.LocalPlayerDetached -= OnDetached;
        _window?.Close();
        _window?.Dispose();
        _window = null;
        base.Shutdown();
    }
}
