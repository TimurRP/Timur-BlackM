using Content.Server._BlackM.Hecu;
using Robust.Shared.Player;

namespace Content.Server.Ghost.Roles;

public sealed partial class GhostRoleSystem
{
    private bool CanSeeRestrictedGhostRole(EntityUid uid)
    {
        return !HasComp<HecuGhostRoleSpawnerComponent>(uid) ||
               EntityManager.System<HecuGhostRoleSystem>().IsVisible(uid);
    }

    private bool CanTakeRestrictedGhostRole(EntityUid uid, ICommonSession player)
    {
        return !HasComp<HecuGhostRoleSpawnerComponent>(uid) ||
               EntityManager.System<HecuGhostRoleSystem>().IsAvailableTo(uid, player);
    }

    private string? GetRestrictedGhostRoleDenialReason(EntityUid uid, ICommonSession? player)
    {
        return HasComp<HecuGhostRoleSpawnerComponent>(uid)
            ? EntityManager.System<HecuGhostRoleSystem>().GetDenialReason(uid, player)
            : null;
    }
}
