using System.Linq;
using Content.Shared._BlackM.Kovak;
using Content.Shared.Preferences;

namespace Content.Client._BlackM.Kovak;

internal static class KovakLobbyView
{
    public static bool IsCanonical(IEntityManager entities)
    {
        return entities.TrySystem<KovakScenarioSystem>(out var scenario) && scenario.IsCanonical;
    }

    public static bool HasUnavailablePreference(IEntityManager entities, HumanoidCharacterProfile? profile)
    {
        return IsCanonical(entities) && profile != null &&
            profile.JobPriorities.Any(p => p.Value != JobPriority.Never && KovakScenarioRoles.IsHiddenJob(p.Key));
    }
}
