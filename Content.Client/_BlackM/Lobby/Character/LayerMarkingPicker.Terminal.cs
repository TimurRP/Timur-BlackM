using System.Linq;
using Content.Shared._BlackM.Belly;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Client.Humanoid;

public sealed partial class LayerMarkingPicker
{
    internal bool IsEarLayer => HumanoidCharacterProfile.IsLobbyEarLayer(_layer);

    internal bool IsBellyLayer
    {
        get
        {
            if (_layer != BellyAccess.Layer || _allMarkings.Count == 0)
                return false;

            var prototypes = IoCManager.Resolve<IPrototypeManager>();
            return _allMarkings.Keys.All(id => BellyAccess.IsBellyMarking(prototypes, id));
        }
    }
}
