using Content.Client.Administration.Managers;
using Content.Shared.Administration;
using Content.Shared.Ghost.Components;
using Robust.Client.Player;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.StatusIcons;

public sealed partial class AdminGhostStatusSystem : EntitySystem
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IPlayerManager _player = default!;

    private static readonly EntProtoId AdminObserver = "AdminObserver";

    public bool CanSeeRestrictedIcons =>
        _admin.HasFlag(AdminFlags.Admin)
        && _player.LocalEntity is { } viewer
        && HasComp<GhostComponent>(viewer)
        && MetaData(viewer).EntityPrototype?.ID == AdminObserver.Id;
}
