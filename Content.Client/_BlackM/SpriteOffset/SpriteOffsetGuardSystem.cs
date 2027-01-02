using System.Numerics;
using Content.Shared._BlackM.Resin;
using Content.Shared._BlackM.RiftHotspot;
using Content.Shared._BlackM.Zombies;
using Content.Shared.Jittering;
using Content.Shared.Medical.Cryogenics;
using Content.Shared.Mobs.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.SpriteOffset;

public sealed partial class SpriteOffsetGuardSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private const float SettleTime = 0.4f;
    private const float Epsilon = 0.0005f;

    private readonly Dictionary<string, Vector2> _rest = new();
    private readonly Dictionary<EntityUid, Watch> _watch = new();
    private readonly List<EntityUid> _gone = new();

    private EntityQuery<MetaDataComponent> _metaQuery;

    private struct Watch
    {
        public Vector2 Offset;
        public float Stable;
    }

    public override void Initialize()
    {
        base.Initialize();
        _metaQuery = GetEntityQuery<MetaDataComponent>();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _rest.Clear();
        _watch.Clear();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EntityPrototype>())
            _rest.Clear();
    }

    public Vector2 Rest(EntityUid uid)
    {
        return _metaQuery.TryComp(uid, out var meta) ? Rest(meta) : Vector2.Zero;
    }

    public void Reset(EntityUid uid)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        _sprite.SetOffset((uid, sprite), Rest(uid));
        _watch.Remove(uid);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<MobStateComponent, SpriteComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var sprite, out var meta))
        {
            var rest = Rest(meta);
            var offset = sprite.Offset;

            if ((offset - rest).LengthSquared() < Epsilon * Epsilon || Busy(uid))
            {
                _watch.Remove(uid);
                continue;
            }

            if (!_watch.TryGetValue(uid, out var watch) || (watch.Offset - offset).LengthSquared() > Epsilon * Epsilon)
            {
                _watch[uid] = new Watch { Offset = offset };
                continue;
            }

            watch.Stable += frameTime;
            if (watch.Stable < SettleTime)
            {
                _watch[uid] = watch;
                continue;
            }

            _sprite.SetOffset((uid, sprite), rest);
            _watch.Remove(uid);
        }

        if (_watch.Count == 0)
            return;

        _gone.Clear();
        foreach (var uid in _watch.Keys)
        {
            if (TerminatingOrDeleted(uid) || !HasComp<MobStateComponent>(uid))
                _gone.Add(uid);
        }

        foreach (var uid in _gone)
            _watch.Remove(uid);

        _gone.Clear();
    }

    private bool Busy(EntityUid uid)
    {
        return HasComp<RiftLeapComponent>(uid) ||
               HasComp<JitteringComponent>(uid) ||
               HasComp<XenEmergingComponent>(uid) ||
               HasComp<BlackMResinEmergingComponent>(uid) ||
               HasComp<InsideCryoPodComponent>(uid);
    }

    private Vector2 Rest(MetaDataComponent meta)
    {
        if (meta.EntityPrototype is not { } proto)
            return Vector2.Zero;

        if (_rest.TryGetValue(proto.ID, out var rest))
            return rest;

        rest = proto.TryGetComponent<SpriteComponent>(out var sprite, EntityManager.ComponentFactory)
            ? sprite.Offset
            : Vector2.Zero;

        _rest[proto.ID] = rest;
        return rest;
    }
}
