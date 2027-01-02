using Content.Shared._BlackM.Vehicles.Helicopter;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Vehicles.Helicopter;

public sealed partial class BMParachuteSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlay = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private readonly Dictionary<EntityUid, SpriteComponent> _hidden = new();
    private readonly List<EntityUid> _cleanup = new();

    public override void Initialize()
    {
        base.Initialize();
        _overlay.AddOverlay(new BMParachuteOverlay(this));
        SubscribeLocalEvent<BMParachutingComponent, ComponentShutdown>(OnShutdown);
    }

    public override void Shutdown()
    {
        foreach (var uid in new List<EntityUid>(_hidden.Keys))
        {
            Restore(uid);
        }

        _overlay.RemoveOverlay<BMParachuteOverlay>();
        base.Shutdown();
    }

    private void OnShutdown(Entity<BMParachutingComponent> ent, ref ComponentShutdown args)
    {
        Restore(ent.Owner);
    }

    internal bool TryGetBody(EntityUid uid, out SpriteComponent sprite)
    {
        return _hidden.TryGetValue(uid, out sprite!) && sprite.LifeStage <= ComponentLifeStage.Running;
    }

    internal static bool IsDescending(BMParachutingComponent chute, TimeSpan now)
    {
        return chute.LifeStage <= ComponentLifeStage.Running
               && float.IsFinite(chute.Duration) && chute.Duration > 0f
               && float.IsFinite(chute.Height)
               && SharedBMHelicopterSystem.GetParachuteProgress(chute, now) < 1f;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = _timing.CurTime;

        _cleanup.Clear();
        foreach (var (uid, sprite) in _hidden)
        {
            if (TerminatingOrDeleted(uid)
                || sprite.LifeStage > ComponentLifeStage.Running
                || !TryComp<BMParachutingComponent>(uid, out var chute)
                || !IsDescending(chute, now))
            {
                _cleanup.Add(uid);
            }
        }

        foreach (var uid in _cleanup)
        {
            Restore(uid);
        }

        var query = EntityQueryEnumerator<BMParachutingComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var chute, out var sprite))
        {
            if (_hidden.ContainsKey(uid) || !IsDescending(chute, now))
                continue;

            if (!sprite.Visible)
                continue;

            _sprite.SetVisible((uid, sprite), false);
            _hidden[uid] = sprite;
        }
    }

    private void Restore(EntityUid uid)
    {
        if (!_hidden.Remove(uid, out var sprite))
            return;

        if (!TerminatingOrDeleted(uid) && sprite.LifeStage <= ComponentLifeStage.Running)
            _sprite.SetVisible((uid, sprite), true);
    }
}
