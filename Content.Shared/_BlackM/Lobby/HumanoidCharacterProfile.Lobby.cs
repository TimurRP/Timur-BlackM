using System.Linq;
using Content.Shared.Humanoid;

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    private static readonly HumanoidVisualLayers[] LobbyEarLayers =
        [HumanoidVisualLayers.HeadTop, HumanoidVisualLayers.Special];

    public static bool IsLobbyEarLayer(HumanoidVisualLayers layer) => LobbyEarLayers.Contains(layer);

    public static HumanoidCharacterProfile RandomForLobby(HashSet<string>? ignoredSpecies = null) =>
        FilterLobbyRoll(Random(ignoredSpecies));

    public static HumanoidCharacterProfile RandomForLobby(RandomizeCfg config, HumanoidCharacterProfile saved)
    {
        var profile = Random(config, saved);
        return (config & RandomizeCfg.Markings) != 0 ? FilterLobbyRoll(profile) : profile;
    }

    public static HumanoidCharacterProfile RandomForLobbyWithSpecies(string species) =>
        FilterLobbyRoll(RandomWithSpecies(species));

    private static HumanoidCharacterProfile FilterLobbyRoll(HumanoidCharacterProfile profile)
    {
        if (profile.Species != DefaultSpecies)
            return profile;

        foreach (var layers in profile.Appearance.Markings.Values)
        {
            foreach (var layer in LobbyEarLayers)
                layers.Remove(layer);
        }

        return profile;
    }

    public void PreserveLobbyRolePreferences(HumanoidCharacterProfile? saved)
    {
        _antagPreferences = saved == null ? new() : new(saved.AntagPreferences);
        _loadouts = saved?.Loadouts.ToDictionary(pair => pair.Key, pair =>
        {
            var copy = pair.Value.Clone();
            copy.Points = pair.Value.Points;
            return copy;
        }) ?? new();
    }
}
