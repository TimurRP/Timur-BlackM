using Content.Shared._BlackM.AltActionEffect;
using Robust.Client.Graphics;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.AltActionEffect;

public sealed partial class AltActionEffectSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    public readonly List<ActiveAltEffect> Effects = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<AltActionEffectEvent>(OnNetworkEffect);
        _overlays.AddOverlay(new AltActionEffectOverlay(this));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<AltActionEffectOverlay>();
        Effects.Clear();
    }

    private void OnNetworkEffect(AltActionEffectEvent ev)
    {
        if (!TryGetEntity(ev.Target, out var maybeTarget) || maybeTarget is not { } target || Deleted(target))
            return;

        Effects.RemoveAll(e => e.Target == target);
        Effects.Add(new ActiveAltEffect(target, _timing.RealTime));
    }
}

public record struct ActiveAltEffect(EntityUid Target, TimeSpan Start);
