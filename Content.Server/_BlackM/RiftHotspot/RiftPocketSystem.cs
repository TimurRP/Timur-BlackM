using System.Numerics;
using Content.Server.Chat.Systems;
using Content.Server._BlackM.Environment;
using Content.Shared.Camera;
using Content.Shared.Chat;
using Content.Shared.DoAfter;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Jittering;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared._BlackM.RiftHotspot;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.RiftHotspot;

public sealed partial class RiftPocketSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ITileDefinitionManager _tileDefs = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private TileSystem _tiles = default!;
    [Dependency] private NoSpaceSystem _noSpace = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedCameraRecoilSystem _recoil = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private RiftHotspotSystem _hotspot = default!;

    private static readonly EntProtoId ShatterEffect = "EffectRiftShatterBlackM";
    private static readonly EntProtoId CoreRemnant = "RiftCoreRemnantBlackM";

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan BeamSoundInterval = TimeSpan.FromSeconds(2.5);
    private static readonly TimeSpan LeapCooldown = TimeSpan.FromSeconds(2);
    private const float LeapReference = 14f;

    private readonly HashSet<EntityUid> _pendingEject = new();
    private readonly List<EntityUid> _buffer = new();
    private readonly List<EntityCoordinates> _landing = new();
    private readonly Dictionary<EntityUid, TimeSpan> _nextBeamSound = new();
    private readonly List<Vector2> _spotBuffer = new();
    private readonly List<Vector2> _occupantBuffer = new();
    private readonly HashSet<(EntityUid Pad, EntityUid User)> _pendingLeap = new();
    private readonly List<(EntityUid Pad, EntityUid User)> _leapBuffer = new();
    private readonly Dictionary<EntityUid, TimeSpan> _leapCooldown = new();
    private TimeSpan _nextUpdate;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RiftPocketLinkComponent, StartCollideEvent>(OnEntryCollide);
        SubscribeLocalEvent<RiftPocketLinkComponent, EntityTerminatingEvent>(OnHotspotTerminating);
        SubscribeLocalEvent<RiftPocketOccupantComponent, EntitySpokeEvent>(OnOccupantSpoke);
        SubscribeLocalEvent<RiftPocketOccupantComponent, MobStateChangedEvent>(OnOccupantMobState);
        SubscribeLocalEvent<RiftDisruptorComponent, AfterInteractEvent>(OnDisruptorInteract);
        SubscribeLocalEvent<RiftCoreComponent, InteractHandEvent>(OnCoreInteractHand);
        SubscribeLocalEvent<RiftCoreComponent, RiftCoreBreakDoAfterEvent>(OnCoreBreak);
        SubscribeLocalEvent<RiftJumpPadComponent, StartCollideEvent>(OnPadCollide);
        SubscribeLocalEvent<RiftLeapComponent, RiftLeapLandedEvent>(OnLeapLanded);
    }

    private void OnEntryCollide(Entity<RiftPocketLinkComponent> ent, ref StartCollideEvent args)
    {
        if (args.OurFixtureId != ent.Comp.EntryFixture)
            return;

        var user = args.OtherEntity;
        if (!TryComp<RiftHotspotComponent>(ent, out var hotspot) ||
            hotspot.Sealed ||
            hotspot.CollapseStart != null ||
            _timing.CurTime < hotspot.OpenStart + hotspot.OpenDuration ||
            !CanTravel(user))
            return;

        Enter(ent, hotspot, user);
    }

    private bool CanTravel(EntityUid uid)
    {
        return HasComp<HumanoidProfileComponent>(uid) &&
               !HasComp<RiftPocketOccupantComponent>(uid) &&
               _mobState.IsAlive(uid) &&
               !Transform(uid).Anchored;
    }

    private void Enter(Entity<RiftPocketLinkComponent> ent, RiftHotspotComponent hotspot, EntityUid user)
    {
        if (!TryGetPocket(ent, hotspot, out var map, out var pocket))
            return;

        if (!hotspot.Breached)
        {
            hotspot.Breached = true;
            Dirty(ent.Owner, hotspot);
        }

        _audio.PlayPvs(ent.Comp.EnterSound, ent.Owner);

        var landing = new EntityCoordinates(pocket.Grid, pocket.Arrival + new Vector2(_random.NextFloat(1.2f, 1.8f), _random.NextFloat(-0.7f, 0.7f)));
        Teleport(user, landing);
        _audio.PlayPvs(ent.Comp.EnterSound, landing);

        var occupant = EnsureComp<RiftPocketOccupantComponent>(user);
        occupant.Hotspot = ent.Owner;
        occupant.Map = map;

        if (pocket.NextRespawn == TimeSpan.Zero)
            pocket.NextRespawn = _timing.CurTime + ent.Comp.RespawnInterval;

        _popup.PopupEntity(Loc.GetString("rift-pocket-enter"), user, user, PopupType.LargeCaution);
    }

    private bool TryGetPocket(Entity<RiftPocketLinkComponent> ent, RiftHotspotComponent hotspot, out EntityUid map, out RiftPocketComponent pocket)
    {
        if (ent.Comp.Map is { } existing && TryComp(existing, out RiftPocketComponent? found) && !TerminatingOrDeleted(existing))
        {
            map = existing;
            pocket = found;
            return true;
        }

        map = BuildPocket(ent, hotspot);
        if (TryComp(map, out RiftPocketComponent? built))
        {
            pocket = built;
            return true;
        }

        pocket = default!;
        return false;
    }

    private void OnHotspotTerminating(Entity<RiftPocketLinkComponent> ent, ref EntityTerminatingEvent args)
    {
        if (ent.Comp.Map is not { } map)
            return;

        EjectAll(ent, map);
        ent.Comp.Map = null;
        ent.Comp.Grid = null;

        if (!TerminatingOrDeleted(map))
            QueueDel(map);
    }

    private void EjectAll(Entity<RiftPocketLinkComponent> ent, EntityUid map)
    {
        _buffer.Clear();
        var query = EntityQueryEnumerator<HumanoidProfileComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid == map)
                _buffer.Add(uid);
        }

        foreach (var uid in _buffer)
            Eject(uid, ent.Owner, ent.Comp);

        _buffer.Clear();
    }

    private void OnOccupantSpoke(Entity<RiftPocketOccupantComponent> ent, ref EntitySpokeEvent args)
    {
        if (!IsInside(ent))
        {
            RemCompDeferred<RiftPocketOccupantComponent>(ent);
            return;
        }

        var type = args.ObfuscatedMessage != null ? InGameICChatType.Whisper : InGameICChatType.Speak;
        _chat.TrySendInGameICMessage(ent.Comp.Hotspot,
            args.Message,
            type,
            ChatTransmitRange.Normal,
            hideLog: true,
            nameOverride: Loc.GetString("rift-pocket-unknown"),
            checkRadioPrefix: false,
            ignoreActionBlocker: true);
    }

    private bool IsInside(Entity<RiftPocketOccupantComponent> ent)
    {
        return !TerminatingOrDeleted(ent.Comp.Hotspot) && Transform(ent).MapUid == ent.Comp.Map;
    }

    private void OnOccupantMobState(Entity<RiftPocketOccupantComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Alive)
            return;

        if (!IsInside(ent))
        {
            RemCompDeferred<RiftPocketOccupantComponent>(ent);
            return;
        }

        if (!HasDisruptor(ent))
            _pendingEject.Add(ent);
    }

    private bool HasDisruptor(EntityUid uid)
    {
        if (HasComp<RiftDisruptorComponent>(uid))
            return true;

        if (!TryComp<ContainerManagerComponent>(uid, out var manager))
            return false;

        foreach (var container in _container.GetAllContainers(uid, manager))
        {
            foreach (var contained in container.ContainedEntities)
            {
                if (HasDisruptor(contained))
                    return true;
            }
        }

        return false;
    }

    private void Eject(EntityUid uid, EntityUid hotspot, RiftPocketLinkComponent link)
    {
        if (TerminatingOrDeleted(uid))
            return;

        RemComp<RiftLeapComponent>(uid);
        RemComp<RiftPocketOccupantComponent>(uid);
        _leapCooldown.Remove(uid);

        var hotspotXform = Transform(hotspot);
        var landing = FindLanding(hotspot, hotspotXform);
        Teleport(uid, landing);
        _audio.PlayPvs(link.SpitSound, hotspotXform.Coordinates);
        _jitter.DoJitter(uid, TimeSpan.FromSeconds(2), true, 4f, 6f);
    }

    private EntityCoordinates FindLanding(EntityUid hotspot, TransformComponent xform)
    {
        _landing.Clear();
        if (xform.GridUid is { } gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
        {
            var origin = _maps.LocalToTile(gridUid, grid, xform.Coordinates);
            for (var dx = -3; dx <= 3; dx++)
            {
                for (var dy = -3; dy <= 3; dy++)
                {
                    var dist = dx * dx + dy * dy;
                    if (dist < 2 || dist > 9)
                        continue;

                    var tile = origin + new Vector2i(dx, dy);
                    if (!_maps.TryGetTileRef(gridUid, grid, tile, out var tileRef) || tileRef.Tile.IsEmpty || _turf.IsSpace(tileRef))
                        continue;

                    var coords = _maps.GridTileToLocal(gridUid, grid, tile);
                    if (_lookup.AnyEntitiesIntersecting(coords, LookupFlags.Static) ||
                        !_interaction.InRangeUnobstructed(hotspot, coords, range: 5f))
                        continue;

                    _landing.Add(coords);
                }
            }
        }

        if (_landing.Count > 0)
            return _random.Pick(_landing);

        return xform.Coordinates.Offset(new Vector2(1f, 0f));
    }

    private void Teleport(EntityUid uid, EntityCoordinates target)
    {
        RemComp<RiftLeapComponent>(uid);
        StopPulls(uid);

        _transform.SetMapCoordinates(uid, _transform.ToMapCoordinates(target));
        _transform.AttachToGridOrMap(uid);
    }

    private void OnDisruptorInteract(Entity<RiftDisruptorComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || args.Target is not { } target || !TryComp<RiftCoreComponent>(target, out var core))
            return;

        args.Handled = true;

        if (core.BreakStart != null)
        {
            _popup.PopupEntity(Loc.GetString("rift-core-busy"), target, args.User);
            return;
        }

        if (!_interaction.InRangeUnobstructed(args.User, target, ent.Comp.Range))
        {
            _popup.PopupEntity(Loc.GetString("rift-core-too-far"), target, args.User);
            return;
        }

        var doAfter = new DoAfterArgs(EntityManager, args.User, core.BreakDuration, new RiftCoreBreakDoAfterEvent(), target, target: target, used: ent.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = false,
            NeedHand = true,
            DistanceThreshold = ent.Comp.Range + 0.5f,
        };

        if (!_doAfter.TryStartDoAfter(doAfter))
            return;

        core.BreakStart = _timing.CurTime;
        core.Breaker = args.User;
        Dirty(target, core);
        SetMood(target, core.BreakStart, core.BreakDuration);

        if (TryComp(Transform(target).MapUid, out RiftPocketComponent? pocket) && TryComp(pocket.Hotspot, out RiftPocketLinkComponent? link))
            _audio.PlayPvs(link.BeamSound, target);

        _nextBeamSound[target] = _timing.CurTime + BeamSoundInterval;
        _popup.PopupEntity(Loc.GetString("rift-core-break-start", ("user", args.User)), target, PopupType.MediumCaution);
    }

    private void OnCoreInteractHand(Entity<RiftCoreComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("rift-core-need-tool"), ent, args.User);
    }

    private void OnCoreBreak(Entity<RiftCoreComponent> ent, ref RiftCoreBreakDoAfterEvent args)
    {
        ent.Comp.BreakStart = null;
        ent.Comp.Breaker = null;
        Dirty(ent);
        _nextBeamSound.Remove(ent);
        SetMood(ent, null, ent.Comp.BreakDuration);

        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        DestroyCore(ent);
    }

    private void DestroyCore(Entity<RiftCoreComponent> ent)
    {
        var xform = Transform(ent);
        if (!TryComp(xform.MapUid, out RiftPocketComponent? pocket) || pocket.CoreDestroyed)
            return;

        var map = xform.MapUid.Value;
        var coords = xform.Coordinates;
        var corePos = _transform.GetWorldPosition(xform);

        Spawn(ShatterEffect, coords);
        Spawn(CoreRemnant, coords);

        if (TryComp(pocket.Hotspot, out RiftPocketLinkComponent? link))
        {
            _audio.PlayPvs(link.ShatterSound, coords);
            _audio.PlayPvs(link.CollapseSound, coords);
            pocket.CloseAt = _timing.CurTime + link.ReturnDelay;
        }

        foreach (var mob in pocket.Alive)
        {
            if (TerminatingOrDeleted(mob))
                continue;

            QueueDel(mob);
        }

        pocket.Alive.Clear();
        pocket.CoreDestroyed = true;

        if (TryComp<RiftPocketMoodComponent>(map, out var mood))
        {
            mood.BreakStart = null;
            mood.ShatterStart = _timing.CurTime;
            Dirty(map, mood);
        }

        pocket.Core = null;
        QueueDel(ent);

        if (TryComp<RiftHotspotComponent>(pocket.Hotspot, out var hotspot))
        {
            hotspot.Sealed = true;
            Dirty(pocket.Hotspot, hotspot);
            _popup.PopupCoordinates(Loc.GetString("rift-hotspot-sealed"), Transform(pocket.Hotspot).Coordinates, PopupType.LargeCaution);
        }

        var query = EntityQueryEnumerator<HumanoidProfileComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var other))
        {
            if (other.MapUid != map)
                continue;

            var delta = _transform.GetWorldPosition(other) - corePos;
            var dir = delta.LengthSquared() > 0.01f ? Vector2.Normalize(delta) : new Vector2(1f, 0f);
            _recoil.KickCamera(uid, dir * 1.2f);
            _jitter.DoJitter(uid, TimeSpan.FromSeconds(2.5), true, 6f, 8f);
            _popup.PopupEntity(Loc.GetString("rift-core-destroyed"), uid, uid, PopupType.LargeCaution);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_pendingEject.Count > 0)
        {
            _buffer.Clear();
            _buffer.AddRange(_pendingEject);
            _pendingEject.Clear();

            foreach (var uid in _buffer)
            {
                if (!TryComp<RiftPocketOccupantComponent>(uid, out var occupant) ||
                    !TryComp<RiftPocketLinkComponent>(occupant.Hotspot, out var link) ||
                    !IsInside((uid, occupant)))
                    continue;

                Eject(uid, occupant.Hotspot, link);
                _popup.PopupEntity(Loc.GetString("rift-pocket-spat"), uid, PopupType.MediumCaution);
            }

            _buffer.Clear();
        }

        UpdateLeaps();

        var now = _timing.CurTime;
        UpdateBeams(now);

        if (now < _nextUpdate)
            return;

        _nextUpdate = now + Interval;

        var query = EntityQueryEnumerator<RiftPocketComponent>();
        while (query.MoveNext(out var uid, out var pocket))
        {
            if (TerminatingOrDeleted(pocket.Hotspot) || !TryComp<RiftPocketLinkComponent>(pocket.Hotspot, out var link))
            {
                QueueDel(uid);
                continue;
            }

            pocket.Alive.RemoveWhere(mob => TerminatingOrDeleted(mob) || !_mobState.IsAlive(mob));
            var living = CountLiving(uid);

            if (!pocket.CoreDestroyed)
            {
                var breaking = TryComp<RiftCoreComponent>(pocket.Core, out var core) && core.BreakStart != null;
                if (living > 0 && !breaking && now >= pocket.NextRespawn && pocket.Alive.Count < link.MaxAlive)
                {
                    pocket.NextRespawn = now + link.RespawnInterval;
                    SpawnInnerMob(uid, pocket, link);
                }

                continue;
            }

            if (living == 0 && (pocket.CloseAt is not { } at || at > now + link.EmptyCloseDelay))
                pocket.CloseAt = now + link.EmptyCloseDelay;

            if (pocket.CloseAt is not { } close)
                continue;

            if (now < close)
                continue;

            pocket.CloseAt = null;
            EjectAll((pocket.Hotspot, link), uid);
            _hotspot.Collapse(pocket.Hotspot);
        }
    }

    private void SetMood(EntityUid core, TimeSpan? start, TimeSpan duration)
    {
        if (Transform(core).MapUid is not { } map || !TryComp<RiftPocketMoodComponent>(map, out var mood) || mood.ShatterStart != null)
            return;

        if (mood.BreakStart == start && mood.BreakDuration == duration)
            return;

        mood.BreakStart = start;
        mood.BreakDuration = duration;
        Dirty(map, mood);
    }

    private int CountLiving(EntityUid map)
    {
        var count = 0;
        var query = EntityQueryEnumerator<RiftPocketOccupantComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid == map && _mobState.IsAlive(uid))
                count++;
        }

        return count;
    }

    private void UpdateBeams(TimeSpan now)
    {
        var query = EntityQueryEnumerator<RiftCoreComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var core, out var xform))
        {
            if (core.BreakStart is not { } start)
                continue;

            if (now > start + core.BreakDuration + TimeSpan.FromSeconds(2) || core.Breaker is not { } breaker || TerminatingOrDeleted(breaker))
            {
                core.BreakStart = null;
                core.Breaker = null;
                Dirty(uid, core);
                _nextBeamSound.Remove(uid);
                SetMood(uid, null, core.BreakDuration);
                continue;
            }

            if (!_nextBeamSound.TryGetValue(uid, out var next) || now < next)
                continue;

            _nextBeamSound[uid] = now + BeamSoundInterval;
            if (TryComp(xform.MapUid, out RiftPocketComponent? pocket) && TryComp(pocket.Hotspot, out RiftPocketLinkComponent? link))
                _audio.PlayPvs(link.BeamSound, uid);
        }
    }

    private void SpawnInnerMob(EntityUid map, RiftPocketComponent pocket, RiftPocketLinkComponent link)
    {
        _occupantBuffer.Clear();
        var query = EntityQueryEnumerator<RiftPocketOccupantComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid == map && _mobState.IsAlive(uid))
                _occupantBuffer.Add(_transform.WithEntityId(xform.Coordinates, pocket.Grid).Position);
        }

        if (_occupantBuffer.Count == 0)
            return;

        var target = _random.Pick(_occupantBuffer);
        var spots = NearestIslandSpots(pocket, target);
        if (spots == null || spots.Count == 0)
            return;

        _spotBuffer.Clear();
        foreach (var spot in spots)
        {
            var clear = true;
            foreach (var occupant in _occupantBuffer)
            {
                if ((occupant - spot).LengthSquared() < 25f)
                {
                    clear = false;
                    break;
                }
            }

            if (clear)
                _spotBuffer.Add(spot);
        }

        SpawnMob(pocket, link, _spotBuffer.Count > 0 ? _random.Pick(_spotBuffer) : _random.Pick(spots));
        _spotBuffer.Clear();
        _occupantBuffer.Clear();
    }

    private void SpawnMob(RiftPocketComponent pocket, RiftPocketLinkComponent link, Vector2 spot)
    {
        if (link.Mobs.Count == 0)
            return;

        pocket.Alive.Add(_hotspot.SpawnMob(link.Mobs, new EntityCoordinates(pocket.Grid, spot)));
    }


    private void OnPadCollide(Entity<RiftJumpPadComponent> ent, ref StartCollideEvent args)
    {
        if (args.OurFixtureId != ent.Comp.Fixture || ent.Comp.Grid == null)
            return;

        _pendingLeap.Add((ent.Owner, args.OtherEntity));
    }

    private void UpdateLeaps()
    {
        if (_pendingLeap.Count == 0)
            return;

        _leapBuffer.Clear();
        _leapBuffer.AddRange(_pendingLeap);
        _pendingLeap.Clear();

        foreach (var (pad, user) in _leapBuffer)
        {
            if (!TerminatingOrDeleted(pad) && TryComp<RiftJumpPadComponent>(pad, out var comp))
                TryLeap((pad, comp), user);
        }

        _leapBuffer.Clear();
    }

    private void TryLeap(Entity<RiftJumpPadComponent> pad, EntityUid user)
    {
        if (pad.Comp.Grid is not { } grid ||
            TerminatingOrDeleted(grid) ||
            TerminatingOrDeleted(user) ||
            !HasComp<MobStateComponent>(user) ||
            !_mobState.IsAlive(user) ||
            HasComp<RiftLeapComponent>(user) ||
            _container.IsEntityInContainer(user))
            return;

        if (_leapCooldown.TryGetValue(user, out var ready))
        {
            if (_timing.CurTime < ready)
                return;

            _leapCooldown.Remove(user);
        }

        var userXform = Transform(user);
        if (userXform.Anchored || userXform.MapUid != Transform(pad).MapUid)
            return;

        StopPulls(user);

        var padXform = Transform(pad);
        var from = _transform.GetWorldPosition(userXform);
        var to = _transform.ToMapCoordinates(new EntityCoordinates(grid, pad.Comp.Target)).Position;
        var scale = Math.Clamp((to - from).Length() / LeapReference, 0.9f, 1.45f);
        var leap = new RiftLeapComponent
        {
            From = from,
            To = to,
            Start = _timing.CurTime,
            Duration = pad.Comp.Duration * scale,
            Height = pad.Comp.Height * MathF.Sqrt(scale),
            Color = pad.Comp.Color,
        };
        AddComp(user, leap);
        Dirty(user, leap);

        if (TryComp(padXform.MapUid, out RiftPocketComponent? pocket) && TryComp(pocket.Hotspot, out RiftPocketLinkComponent? link))
            _audio.PlayPvs(link.LeapSound, pad);
    }

    private void OnLeapLanded(Entity<RiftLeapComponent> ent, ref RiftLeapLandedEvent args)
    {
        _leapCooldown[ent.Owner] = _timing.CurTime + LeapCooldown;
        if (TryComp<PhysicsComponent>(ent, out var body))
            _physics.SetLinearVelocity(ent, Vector2.Zero, body: body);
    }

    private void StopPulls(EntityUid uid)
    {
        if (TryComp<PullableComponent>(uid, out var pullable) && pullable.BeingPulled)
            _pulling.TryStopPull(uid, pullable);

        if (TryComp<PullerComponent>(uid, out var puller) && puller.Pulling is { } pulled &&
            TryComp<PullableComponent>(pulled, out var pulledComp))
            _pulling.TryStopPull(pulled, pulledComp, uid);
    }
}
