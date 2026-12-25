using Content.Shared._BlackM.CustomHair;
using Robust.Shared.Network;

namespace Content.Server.Preferences.Managers;

public sealed partial class ServerPreferencesManager
{
    public void RefreshCustomHairStyle(NetUserId owner, Guid id, HairStyleInfo? current)
    {
        if (!_cachedPlayerPrefs.TryGetValue(owner, out var cached) || cached.Prefs == null)
            return;

        foreach (var profile in cached.Prefs.Characters.Values)
        {
            if (profile.CustomHairStyleId == id)
                profile.SetCustomHairStyle(current);
        }
    }
}
