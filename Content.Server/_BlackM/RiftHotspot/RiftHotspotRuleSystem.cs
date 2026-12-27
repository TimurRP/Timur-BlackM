using Content.Server.StationEvents.Events;
using Content.Shared.GameTicking.Components;

namespace Content.Server._BlackM.RiftHotspot;

public sealed partial class RiftHotspotRuleSystem : StationEventSystem<RiftHotspotRuleComponent>
{
    [Dependency] private RiftHotspotSystem _hotspot = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RiftHotspotRuleComponent, RiftHotspotCollapsedEvent>(OnCollapsed);
    }

    protected override void Started(Entity<RiftHotspotRuleComponent, GameRuleComponent> rule, ref GameRuleStartedEvent args)
    {
        base.Started(rule, ref args);
        var (uid, comp, gameRule) = rule;

        if (!Station.TryFindRandomTile(out _, out _, out _, out var coords))
        {
            ForceEndSelf(uid, gameRule);
            return;
        }

        var hotspot = Spawn(comp.Prototype, coords);
        _hotspot.Configure(hotspot, uid);
        comp.Spawned = hotspot;
    }

    private void OnCollapsed(Entity<RiftHotspotRuleComponent> ent, ref RiftHotspotCollapsedEvent args)
    {
        ent.Comp.Spawned = null;
        ForceEndSelf(ent.Owner);
    }

    protected override void Ended(Entity<RiftHotspotRuleComponent> rule, ref GameRuleEndedEvent args)
    {
        base.Ended(rule, ref args);

        if (rule.Comp.Spawned is { } hotspot && !TerminatingOrDeleted(hotspot))
            _hotspot.Collapse(hotspot);

        rule.Comp.Spawned = null;
    }
}
