using Content.Shared.Preferences;

namespace Content.Client.Humanoid;

public sealed partial class LayerMarkingPicker
{
    internal bool IsEarLayer => HumanoidCharacterProfile.IsLobbyEarLayer(_layer);
}
