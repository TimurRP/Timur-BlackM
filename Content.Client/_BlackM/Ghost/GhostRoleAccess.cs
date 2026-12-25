using Content.Client.Players.PlayTimeTracking;
using Content.Shared.Ghost.Roles;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Ghost;

internal static class GhostRoleAccess
{
    public static bool IsAllowed(JobRequirementsManager requirements, GhostRoleInfo role, out FormattedMessage? reason)
    {
        if (role.ServerDeniedReason is { } denial)
        {
            reason = FormattedMessage.FromUnformatted(Loc.GetString(denial));
            return false;
        }

        return requirements.IsAllowed(role.RolePrototypes.Item1, role.RolePrototypes.Item2, null, out reason);
    }
}
