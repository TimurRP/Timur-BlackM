using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.Ghost.Respawn;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class GhostRespawnComponent : Component
{
    [AutoNetworkedField]
    public TimeSpan? AvailableAt;

    public override bool SendOnlyToOwner => true;
}

[Serializable, NetSerializable]
public sealed class GhostRespawnRequestEvent : EntityEventArgs;
