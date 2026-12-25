using Content.Server._BlackM.Hecu;
using Robust.Shared.Player;

namespace Content.Server.Ghost.Roles;

public sealed partial class GhostRoleSystem
{
    private bool CanSeeRestrictedGhostRole(EntityUid uid, ICommonSession? player)
    {
        return !HasComp<HecuGhostRoleSpawnerComponent>(uid) ||
               EntityManager.System<HecuGhostRoleSystem>().IsAvailableTo(uid, player);
    }
}
