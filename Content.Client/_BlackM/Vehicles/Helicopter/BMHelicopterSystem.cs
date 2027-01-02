using Content.Shared._BlackM.Vehicles.Helicopter;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.Map;

namespace Content.Client._BlackM.Vehicles.Helicopter;

public sealed partial class BMHelicopterSystem : SharedBMHelicopterSystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private IInputManager _inputManager = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private InputSystem _inputSystem = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private TimeSpan _nextLocalFire;
    private TimeSpan _nextLocalGun;

    public bool IsLocalCrew(EntityUid heli)
    {
        if (_player.LocalEntity is not { } local)
            return false;

        if (TryComp<EyeComponent>(local, out var eye) && eye.Target == heli)
            return true;

        return Transform(local).GridUid is { } grid
               && TryComp<BMHelicopterInteriorComponent>(grid, out var interior)
               && interior.Helicopter == heli;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!Timing.IsFirstTimePredicted)
            return;

        UpdateRocketInput();
        UpdateGunInput();
    }

    private void UpdateGunInput()
    {
        if (_player.LocalEntity is not { } local
            || !TryComp<BMHelicopterGunnerComponent>(local, out var gunner)
            || gunner.Helicopter is not { } uid
            || !TryComp<BMHelicopterComponent>(uid, out var heli))
        {
            return;
        }

        if (_inputSystem.CmdStates.GetState(EngineKeyFunctions.Use) != BoundKeyState.Down)
            return;

        if (!ReferenceEquals(_ui.CurrentlyHovered, _eyeManager.MainViewport))
            return;

        var now = Timing.CurTime;
        if (now < _nextLocalGun)
            return;

        var mouse = _eyeManager.PixelToMap(_inputManager.MouseScreenPosition);
        if (mouse.MapId == MapId.Nullspace || mouse.MapId != Transform(uid).MapID)
            return;

        var coords = _transform.ToCoordinates(mouse);
        RaiseNetworkEvent(new BMHelicopterFireGunEvent(GetNetEntity(uid), GetNetCoordinates(coords)));

        var ok = heli.GunAmmo > 0 && SharedBMHelicopterSystem.IsRocketAltitudeOk(heli, now);
        _nextLocalGun = now + (ok ? TimeSpan.FromSeconds(1f / Math.Max(1f, heli.GunFireRate)) : TimeSpan.FromSeconds(0.5));
    }

    private void UpdateRocketInput()
    {
        if (_player.LocalEntity is not { } local)
            return;

        if (_inputSystem.CmdStates.GetState(EngineKeyFunctions.Use) != BoundKeyState.Down)
            return;

        if (!ReferenceEquals(_ui.CurrentlyHovered, _eyeManager.MainViewport))
            return;

        var now = Timing.CurTime;
        if (now < _nextLocalFire)
            return;

        var query = EntityQueryEnumerator<BMHelicopterComponent>();
        while (query.MoveNext(out var uid, out var heli))
        {
            if (heli.Pilot != local || !heli.RocketsArmed || heli.State != BMHelicopterState.Flying)
                continue;

            if (now < heli.NextRocket)
                return;

            var tooHigh = !SharedBMHelicopterSystem.IsRocketAltitudeOk(heli, now);

            var mouse = _eyeManager.PixelToMap(_inputManager.MouseScreenPosition);
            if (mouse.MapId == MapId.Nullspace || mouse.MapId != Transform(uid).MapID)
                return;

            var coords = _transform.ToCoordinates(mouse);
            RaiseNetworkEvent(new BMHelicopterFireRocketEvent(GetNetEntity(uid), GetNetCoordinates(coords)));

            _nextLocalFire = now + (tooHigh ? TimeSpan.FromSeconds(1)
                : heli.Rockets > 0 ? heli.RocketCooldown
                : TimeSpan.FromSeconds(1.5));
            return;
        }
    }
}
