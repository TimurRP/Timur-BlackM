using System.Linq;
using Content.Shared._BlackM.Belly;
using Content.Shared.Preferences;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.Preferences.Managers;

public sealed partial class ServerPreferencesManager
{
    public void RefreshBellyAccess(ICommonSession session)
    {
        if (!_cachedPlayerPrefs.TryGetValue(session.UserId, out var cached) || !cached.PrefsLoaded || cached.Prefs == null)
            return;

        var prototypes = _dependencies.Resolve<IPrototypeManager>();
        if (!cached.Prefs.Characters.Values.Any(p => BellyAccess.HasBelly(prototypes, p.Appearance)))
            return;

        cached.Prefs = SanitizePreferences(session, cached.Prefs, _dependencies);

        var msg = new MsgPreferencesAndSettings
        {
            Preferences = cached.Prefs,
            Settings = new GameSettings
            {
                MaxCharacterSlots = MaxCharacterSlots,
            },
        };
        _netManager.ServerSendMessage(msg, session.Channel);
    }
}
