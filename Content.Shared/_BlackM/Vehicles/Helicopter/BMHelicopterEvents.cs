using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.Vehicles.Helicopter;

public sealed partial class BMHelicopterLiftActionEvent : InstantActionEvent;

public sealed partial class BMHelicopterAltitudeActionEvent : InstantActionEvent;

public sealed partial class BMHelicopterRocketsActionEvent : InstantActionEvent;

[Serializable, NetSerializable]
public sealed partial class BMHelicopterBoardDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class BMHelicopterJumpDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class BMHelicopterRearmDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed class BMHelicopterFireRocketEvent : EntityEventArgs
{
    public NetEntity Helicopter;
    public NetCoordinates Target;

    public BMHelicopterFireRocketEvent(NetEntity helicopter, NetCoordinates target)
    {
        Helicopter = helicopter;
        Target = target;
    }
}

[Serializable, NetSerializable]
public sealed class BMHelicopterFireGunEvent : EntityEventArgs
{
    public NetEntity Helicopter;
    public NetCoordinates Target;

    public BMHelicopterFireGunEvent(NetEntity helicopter, NetCoordinates target)
    {
        Helicopter = helicopter;
        Target = target;
    }
}
