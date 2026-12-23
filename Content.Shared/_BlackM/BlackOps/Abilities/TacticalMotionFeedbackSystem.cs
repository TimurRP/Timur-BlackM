using System.Numerics;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Shared._BlackM.BlackOps;

[Serializable, NetSerializable]
public sealed class TacticalDashCueEvent(NetEntity performer, bool stopping, Vector2 direction) : EntityEventArgs
{
    public readonly NetEntity Performer = performer;
    public readonly bool Stopping = stopping;
    public readonly Vector2 Direction = direction;
}

public sealed partial class TacticalMotionFeedbackSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;

    public static readonly ProtoId<PhaseFeedbackPrototype> Settings = "TacticalMotionFeedback";

    private sealed class Trail
    {
        public EntityCoordinates Sample;
        public Vector2 Heading;
    }

    private readonly Dictionary<EntityUid, Trail> _trails = new();
    private readonly List<EntityUid> _stale = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DashActiveComponent, ComponentStartup>(OnStart);
        SubscribeLocalEvent<DashActiveComponent, ComponentRemove>(OnEnd);
    }

    public void PlayDodgeAvoided(EntityUid uid)
    {
        if (_net.IsServer)
            _audio.PlayPvs(_prototypes.Index(Settings).AvoidSound, uid);
    }

    private void OnStart(Entity<DashActiveComponent> ent, ref ComponentStartup args)
    {
        if (_net.IsClient)
            return;

        var position = _transform.GetMoverCoordinates(ent.Owner);
        var dir = _transform.GetWorldRotation(ent.Owner).ToWorldVec();
        _trails[ent.Owner] = new Trail { Sample = position, Heading = dir };
        Publish(ent.Owner, false, dir);
    }

    private void OnEnd(Entity<DashActiveComponent> ent, ref ComponentRemove args)
    {
        if (_net.IsClient || !_trails.Remove(ent.Owner, out var trail) || TerminatingOrDeleted(ent.Owner) ||
            ent.Comp.EndsAt > _timing.CurTime)
            return;

        _audio.PlayPvs(_prototypes.Index(Settings).PlantSound, _transform.GetMoverCoordinates(ent.Owner));
        Publish(ent.Owner, true, trail.Heading);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_net.IsClient || _trails.Count == 0)
            return;

        var settings = _prototypes.Index(Settings);
        foreach (var (uid, trail) in _trails)
        {
            if (TerminatingOrDeleted(uid))
            {
                _stale.Add(uid);
                continue;
            }

            var position = _transform.GetMoverCoordinates(uid);
            if (position.EntityId == trail.Sample.EntityId)
            {
                var delta = position.Position - trail.Sample.Position;
                var distance = delta.Length();
                if (distance > 0f && distance > settings.MinMotionSpeed * frameTime && distance < settings.MotionBreakDistance)
                    trail.Heading = _transform.GetWorldRotation(position.EntityId).RotateVec(delta / distance);
            }

            trail.Sample = position;
        }

        foreach (var uid in _stale)
            _trails.Remove(uid);
        _stale.Clear();
    }

    private void Publish(EntityUid uid, bool stopping, Vector2 direction)
    {
        RaiseNetworkEvent(new TacticalDashCueEvent(GetNetEntity(uid), stopping, direction),
            Filter.Pvs(uid, entityManager: EntityManager));
    }
}
