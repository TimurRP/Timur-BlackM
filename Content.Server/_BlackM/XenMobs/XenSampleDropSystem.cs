using Content.Shared.Mobs;
using Robust.Shared.Prototypes;

namespace Content.Server._BlackM.XenMobs;

[RegisterComponent]
public sealed partial class XenSampleDropComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Sample;

    [DataField]
    public bool Dropped;
}

public sealed partial class XenSampleDropSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<XenSampleDropComponent, MobStateChangedEvent>(OnMobStateChanged);
    }

    private void OnMobStateChanged(Entity<XenSampleDropComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || ent.Comp.Dropped)
            return;

        ent.Comp.Dropped = true;
        SpawnAtPosition(ent.Comp.Sample, Transform(ent).Coordinates);
    }
}
