using System.Numerics;
using Content.Shared._BlackM.CCVar;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Client.Audio;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Sources;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Acoustics;

public enum AcousticSpace : byte
{
    Open,
    Cupboard,
    SmallRoom,
    MediumRoom,
    LargeRoom,
    Hall,
    Hangar,
    ShortCorridor,
    LongCorridor,
    Cave,
    CaveTunnel,
}

public sealed partial class RoomAcousticsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TurfSystem _turf = default!;

    private const int RayCount = 16;
    private const int HalfRays = RayCount / 2;
    private const float RayLength = 28f;
    private const float MinHitDistance = 0.05f;
    private const float ResampleDistance = 0.75f;
    private const float MuffledOcclusion = 0.45f;
    private const float MaxVoiceMuffle = 12f;
    private const float VoiceMufflePerUnit = 5f;

    private const int MaxPendingEchoes = 16;
    private const float MinReflectDistance = 4.5f;
    private const float MinExtraPath = 7f;
    private const float EchoSpeed = 42f;
    private const float EchoMaxOcclusion = 1.2f;
    private const float EchoMinVolume = -28f;
    private const float EchoMinDelay = 0.16f;
    private const float EchoMaxDelay = 1.1f;

    private static readonly TimeSpan SampleInterval = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan ForcedSampleInterval = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan SwitchDelay = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan EchoCooldown = TimeSpan.FromSeconds(0.07);
    private static readonly TimeSpan PruneInterval = TimeSpan.FromSeconds(2);

    private static readonly Vector2[] RayDirections = BuildDirections();

    private static readonly string[] NaturalTiles =
    {
        "Asteroid", "Cave", "Rock", "Basalt", "Dirt", "Sand", "Snow", "Ice", "Grass", "Planet", "Ironsand", "Gravel",
    };

    private static readonly string[] LoudSounds =
    {
        "/Weapons/Guns/Gunshots/", "/_BlackM/Guns/", "/_BlackM/Explosion/", "/Effects/explosion", "/Effects/Grenades/",
        "/Effects/flash_bang",
    };

    private static readonly string[] MuffledPresets = { "PaddedCell", "SpaceStationCupboard", "Room" };

    private static readonly Dictionary<AcousticSpace, string[]> NormalPresets = new()
    {
        [AcousticSpace.Cupboard] = new[] { "SpaceStationCupboard", "SpaceStationSmallRoom", "Room" },
        [AcousticSpace.SmallRoom] = new[] { "SpaceStationSmallRoom", "Room", "Generic" },
        [AcousticSpace.MediumRoom] = new[] { "SpaceStationMediumRoom", "Room", "Generic" },
        [AcousticSpace.LargeRoom] = new[] { "SpaceStationLargeRoom", "Auditorium", "Generic" },
        [AcousticSpace.Hall] = new[] { "SpaceStationHall", "ConcertHall", "Hangar" },
        [AcousticSpace.Hangar] = new[] { "Hangar", "SpaceStationHall", "Arena" },
        [AcousticSpace.ShortCorridor] = new[] { "SpaceStationShortPassage", "Hallway" },
        [AcousticSpace.LongCorridor] = new[] { "SpaceStationLongPassage", "Hallway", "StoneCorridor" },
        [AcousticSpace.Cave] = new[] { "Cave", "StoneRoom", "Hangar" },
        [AcousticSpace.CaveTunnel] = new[] { "StoneCorridor", "Cave", "Hallway" },
    };

    private static readonly Dictionary<AcousticSpace, string[]> StrongPresets = new()
    {
        [AcousticSpace.Cupboard] = new[] { "SpaceStationSmallRoom", "Bathroom", "Room" },
        [AcousticSpace.SmallRoom] = new[] { "Bathroom", "SpaceStationMediumRoom", "Room" },
        [AcousticSpace.MediumRoom] = new[] { "StoneRoom", "SpaceStationLargeRoom", "Room" },
        [AcousticSpace.LargeRoom] = new[] { "Auditorium", "SpaceStationHall", "Generic" },
        [AcousticSpace.Hall] = new[] { "Hangar", "ConcertHall", "SpaceStationHall" },
        [AcousticSpace.Hangar] = new[] { "Arena", "Hangar", "SpaceStationHall" },
        [AcousticSpace.ShortCorridor] = new[] { "Hallway", "StoneCorridor", "SpaceStationShortPassage" },
        [AcousticSpace.LongCorridor] = new[] { "StoneCorridor", "SpaceStationLongPassage", "Hallway" },
        [AcousticSpace.Cave] = new[] { "Cave", "Arena", "StoneRoom" },
        [AcousticSpace.CaveTunnel] = new[] { "SewerPipe", "StoneCorridor", "Cave" },
    };

    private bool _enabled;
    private bool _strong;

    private readonly float[] _rayDistances = new float[RayCount];
    private readonly bool[] _rayHits = new bool[RayCount];
    private AcousticSpace _space = AcousticSpace.Open;
    private AcousticSpace _candidate = AcousticSpace.Open;
    private TimeSpan _candidateSince;
    private TimeSpan _nextSample;
    private TimeSpan _forcedSample;
    private MapId _sampledMap = MapId.Nullspace;
    private Vector2 _sampledPosition;

    private readonly Dictionary<string, (EntityUid Auxiliary, EntityUid Effect)> _slots = new();
    private readonly Dictionary<string, string?> _resolved = new();
    private readonly HashSet<EntityUid> _owned = new();

    private readonly HashSet<EntityUid> _handled = new();
    private readonly HashSet<EntityUid> _globalRequests = new();
    private readonly HashSet<EntityUid> _echoes = new();
    private readonly List<EntityUid> _stale = new();
    private TimeSpan _nextPrune;

    private readonly List<PendingEcho> _pendingEchoes = new();
    private readonly Dictionary<string, TimeSpan> _echoCooldowns = new();
    private readonly List<int> _candidates = new(RayCount);
    private readonly List<int> _reflections = new(3);

    public AcousticSpace Space => _space;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, BlackMCVars.EchoEnabled, OnEnabledChanged, true);
        Subs.CVar(_cfg, BlackMCVars.EchoStrongPreset, value => _strong = value, true);
        _proto.PrototypesReloaded += OnPrototypesReloaded;
    }

    public override void Shutdown()
    {
        _proto.PrototypesReloaded -= OnPrototypesReloaded;
        Clear();
        base.Shutdown();
    }

    private void OnEnabledChanged(bool value)
    {
        _enabled = value;
        if (!value)
            Clear();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<AudioPresetPrototype>())
            Clear();
    }

    private void Clear()
    {
        foreach (var (auxiliary, effect) in _slots.Values)
        {
            DeleteOwned(auxiliary);
            DeleteOwned(effect);
        }

        _slots.Clear();
        _resolved.Clear();
        _owned.Clear();
        _handled.Clear();
        _globalRequests.Clear();
        _echoes.Clear();
        _pendingEchoes.Clear();
        _echoCooldowns.Clear();
        _space = AcousticSpace.Open;
        _candidate = AcousticSpace.Open;
        _sampledMap = MapId.Nullspace;
    }

    private void DeleteOwned(EntityUid uid)
    {
        if (!TerminatingOrDeleted(uid))
            QueueDel(uid);
    }

    public void AttachGlobal(EntityUid audio)
    {
        if (_enabled)
            _globalRequests.Add(audio);
    }

    public float GetVoiceMuffle(EntityUid source)
    {
        if (!_enabled || !TryGetListener(out var listener))
            return 0f;

        var occlusion = MeasureOcclusion(Transform(source), listener);
        return occlusion <= 0f ? 0f : -MathF.Min(MaxVoiceMuffle, occlusion * VoiceMufflePerUnit);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (!_enabled)
            return;

        var now = _timing.RealTime;
        if (!TryGetListener(out var listener))
        {
            _space = AcousticSpace.Open;
            _sampledMap = MapId.Nullspace;
            _pendingEchoes.Clear();
            return;
        }

        UpdateSpace(listener, now);
        UpdateSounds(listener, now);
        UpdateEchoes(listener, now);

        if (now >= _nextPrune)
        {
            _nextPrune = now + PruneInterval;
            Prune();
        }
    }

    private bool TryGetListener(out MapCoordinates listener)
    {
        listener = _eye.CurrentEye.Position;
        return listener.MapId != MapId.Nullspace;
    }

    private void UpdateSpace(MapCoordinates listener, TimeSpan now)
    {
        var mapChanged = listener.MapId != _sampledMap;
        if (!mapChanged && now < _nextSample)
            return;

        var moved = (listener.Position - _sampledPosition).LengthSquared() >= ResampleDistance * ResampleDistance;
        if (!mapChanged && !moved && now < _forcedSample && _candidate == _space)
            return;

        _nextSample = now + SampleInterval;
        _forcedSample = now + ForcedSampleInterval;
        _sampledMap = listener.MapId;
        _sampledPosition = listener.Position;

        CastRays(listener);
        var space = Classify(listener);

        if (mapChanged || space == _space)
        {
            _space = space;
            _candidate = space;
            return;
        }

        if (space != _candidate)
        {
            _candidate = space;
            _candidateSince = now;
            return;
        }

        if (now - _candidateSince >= SwitchDelay)
            _space = space;
    }

    private void CastRays(MapCoordinates listener)
    {
        var ignored = _player.LocalEntity;

        for (var i = 0; i < RayCount; i++)
        {
            var ray = new CollisionRay(listener.Position, RayDirections[i], (int) CollisionGroup.Impassable);
            var best = RayLength;
            var hit = false;

            foreach (var result in _physics.IntersectRay(listener.MapId, ray, RayLength, ignored, returnOnFirstHit: false))
            {
                if (result.Distance < MinHitDistance || result.Distance >= best)
                    continue;

                best = result.Distance;
                hit = true;
            }

            _rayDistances[i] = best;
            _rayHits[i] = hit;
        }
    }

    private AcousticSpace Classify(MapCoordinates listener)
    {
        if (!TryGetGround(listener, out var natural))
            return AcousticSpace.Open;

        var hits = 0;
        var sum = 0f;
        for (var i = 0; i < RayCount; i++)
        {
            if (_rayHits[i])
                hits++;

            sum += _rayDistances[i];
        }

        var enclosure = hits / (float) RayCount;
        if (enclosure < 0.4f)
            return AcousticSpace.Open;

        var radius = sum / RayCount;
        var width = float.MaxValue;
        var length = 0f;
        for (var i = 0; i < HalfRays; i++)
        {
            var span = _rayDistances[i] + _rayDistances[i + HalfRays];
            width = MathF.Min(width, span);
            length = MathF.Max(length, span);
        }

        var elongated = width <= 4.5f && length >= width * 2.8f;

        if (natural)
            return elongated || radius < 2.2f ? AcousticSpace.CaveTunnel : AcousticSpace.Cave;

        if (radius < 1.6f)
            return AcousticSpace.Cupboard;

        if (elongated)
            return length >= 14f ? AcousticSpace.LongCorridor : AcousticSpace.ShortCorridor;

        if (enclosure < 0.65f)
            return radius >= 12f ? AcousticSpace.Hangar : AcousticSpace.Hall;

        return radius switch
        {
            < 3.2f => AcousticSpace.SmallRoom,
            < 5.5f => AcousticSpace.MediumRoom,
            < 9f => AcousticSpace.LargeRoom,
            < 15f => AcousticSpace.Hall,
            _ => AcousticSpace.Hangar,
        };
    }

    private bool TryGetGround(MapCoordinates listener, out bool natural)
    {
        natural = false;

        if (!_map.TryFindGridAt(listener, out var gridUid, out var grid))
            return false;

        var tile = _map.GetTileRef(gridUid, grid, _map.WorldToTile(gridUid, grid, listener.Position));
        if (_turf.IsSpace(tile))
            return false;

        var id = _turf.GetContentTileDefinition(tile).ID;
        foreach (var marker in NaturalTiles)
        {
            if (!id.Contains(marker, StringComparison.OrdinalIgnoreCase))
                continue;

            natural = true;
            break;
        }

        return true;
    }

    private void UpdateSounds(MapCoordinates listener, TimeSpan now)
    {
        EntityUid? room = null;
        EntityUid? muffled = null;
        var roomResolved = false;
        var muffledResolved = false;

        var query = EntityQueryEnumerator<AudioComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var audio, out var xform))
        {
            if (audio.LifeStage != ComponentLifeStage.Running || _owned.Contains(uid) || !_handled.Add(uid))
                continue;

            var global = _globalRequests.Remove(uid);
            var positional = xform.MapID != MapId.Nullspace;
            if (!positional && !global)
                continue;

            var occlusion = positional ? MeasureOcclusion(xform, listener) : 0f;
            EntityUid? auxiliary;

            if (occlusion >= MuffledOcclusion)
            {
                if (!muffledResolved)
                {
                    muffled = GetAuxiliary(MuffledPresets);
                    muffledResolved = true;
                }

                auxiliary = muffled;
            }
            else
            {
                if (!roomResolved)
                {
                    room = GetRoomAuxiliary();
                    roomResolved = true;
                }

                auxiliary = room;
            }

            if (audio.Auxiliary == null && TryComp<AudioAuxiliaryComponent>(auxiliary, out var auxComp))
            {
                IAudioSource source = audio;
                source.SetAuxiliary(auxComp.Auxiliary);
            }

            if (positional && !_echoes.Contains(uid))
                ScheduleEchoes(audio, xform, occlusion, listener, now);
        }
    }

    private float MeasureOcclusion(TransformComponent xform, MapCoordinates listener)
    {
        if (xform.MapID != listener.MapId)
            return 0f;

        var delta = _transform.GetWorldPosition(xform) - listener.Position;
        var distance = delta.Length();
        if (distance < 0.5f || !float.IsFinite(distance))
            return 0f;

        return _audio.GetOcclusion(listener, delta, distance);
    }

    private EntityUid? GetRoomAuxiliary()
    {
        if (_space == AcousticSpace.Open)
            return null;

        var table = _strong ? StrongPresets : NormalPresets;
        return table.TryGetValue(_space, out var presets) ? GetAuxiliary(presets) : null;
    }

    private EntityUid? GetAuxiliary(string[] candidates)
    {
        var key = candidates[0];
        if (!_resolved.TryGetValue(key, out var presetId))
        {
            presetId = null;
            foreach (var candidate in candidates)
            {
                if (!_proto.HasIndex<AudioPresetPrototype>(candidate))
                    continue;

                presetId = candidate;
                break;
            }

            if (presetId == null)
                Log.Warning($"No audio preset found among: {string.Join(", ", candidates)}");

            _resolved[key] = presetId;
        }

        if (presetId == null)
            return null;

        if (_slots.TryGetValue(presetId, out var slot))
        {
            if (!TerminatingOrDeleted(slot.Auxiliary) && !TerminatingOrDeleted(slot.Effect))
                return slot.Auxiliary;

            _owned.Remove(slot.Auxiliary);
            _owned.Remove(slot.Effect);
            DeleteOwned(slot.Auxiliary);
            DeleteOwned(slot.Effect);
            _slots.Remove(presetId);
        }

        var preset = _proto.Index<AudioPresetPrototype>(presetId);
        var auxiliary = _audio.CreateAuxiliary();
        var effect = _audio.CreateEffect();
        _audio.SetEffectPreset(effect.Entity, effect.Component, preset);
        _audio.SetEffect(auxiliary.Entity, auxiliary.Component, effect.Entity);

        _slots[presetId] = (auxiliary.Entity, effect.Entity);
        _owned.Add(auxiliary.Entity);
        _owned.Add(effect.Entity);
        return auxiliary.Entity;
    }

    private void ScheduleEchoes(AudioComponent audio, TransformComponent xform, float occlusion,
        MapCoordinates listener, TimeSpan now)
    {
        if (occlusion > EchoMaxOcclusion || _sampledMap != listener.MapId || !HasEchoes(_space))
            return;

        var fileName = audio.FileName;
        if (!IsLoud(fileName) || _echoCooldowns.TryGetValue(fileName, out var until) && now < until)
            return;

        var sourceParams = audio.Params;
        var source = _transform.GetWorldPosition(xform);
        var direct = (source - listener.Position).Length();
        var maxDistance = sourceParams.MaxDistance;
        if (!float.IsFinite(direct) || maxDistance > 0f && direct > maxDistance)
            return;

        ChooseReflections();
        if (_reflections.Count == 0)
            return;

        _echoCooldowns[fileName] = now + EchoCooldown;
        var baseVolume = sourceParams.Volume - (_strong ? 9f : 12f);

        for (var order = 0; order < _reflections.Count && _pendingEchoes.Count < MaxPendingEchoes; order++)
        {
            var ray = _reflections[order];
            var wallDistance = _rayDistances[ray] - 0.6f;
            var wall = _sampledPosition + RayDirections[ray] * wallDistance;
            var extra = (source - wall).Length() + (wall - listener.Position).Length() - direct;
            if (extra < MinExtraPath)
                continue;

            var volume = baseVolume - extra * 0.3f - order * 4.5f;
            if (volume < EchoMinVolume)
                continue;

            var echoParams = sourceParams
                .WithVolume(volume)
                .WithPitchScale(sourceParams.Pitch * (0.985f - order * 0.01f))
                .WithMaxDistance(MathF.Max(maxDistance, wallDistance + 4f))
                .WithLoop(false);

            var delay = Math.Clamp(extra / EchoSpeed, EchoMinDelay, EchoMaxDelay);
            _pendingEchoes.Add(new PendingEcho(now + TimeSpan.FromSeconds(delay), fileName,
                new MapCoordinates(wall, listener.MapId), echoParams));
        }
    }

    private void ChooseReflections()
    {
        _reflections.Clear();
        _candidates.Clear();

        for (var i = 0; i < RayCount; i++)
        {
            if (_rayHits[i] && _rayDistances[i] >= MinReflectDistance)
                _candidates.Add(i);
        }

        _candidates.Sort((a, b) => _rayDistances[b].CompareTo(_rayDistances[a]));

        var limit = _strong ? 3 : 2;
        foreach (var candidate in _candidates)
        {
            var separated = true;
            foreach (var chosen in _reflections)
            {
                var gap = Math.Abs(candidate - chosen);
                if (Math.Min(gap, RayCount - gap) >= 3)
                    continue;

                separated = false;
                break;
            }

            if (!separated)
                continue;

            _reflections.Add(candidate);
            if (_reflections.Count >= limit)
                break;
        }
    }

    private void UpdateEchoes(MapCoordinates listener, TimeSpan now)
    {
        if (_pendingEchoes.Count == 0)
            return;

        if (_player.LocalSession is not { } session)
        {
            _pendingEchoes.Clear();
            return;
        }

        for (var i = _pendingEchoes.Count - 1; i >= 0; i--)
        {
            var echo = _pendingEchoes[i];
            if (now < echo.Time)
                continue;

            _pendingEchoes.RemoveAt(i);
            if (echo.Position.MapId == listener.MapId)
                PlayEcho(echo, session);
        }
    }

    private void PlayEcho(PendingEcho echo, ICommonSession session)
    {
        var mapUid = _map.GetMapOrInvalid(echo.Position.MapId);
        if (!mapUid.IsValid())
            return;

        ResolvedSoundSpecifier sound;
        try
        {
            sound = _audio.ResolveSound(new SoundPathSpecifier(echo.FileName));
        }
        catch (Exception exception)
        {
            Log.Warning($"Failed to resolve echo sound {echo.FileName}: {exception.Message}");
            return;
        }

        var coordinates = _transform.ToCoordinates(mapUid, echo.Position);
        if (_audio.PlayStatic(sound, session, coordinates, echo.Params) is { } played)
            _echoes.Add(played.Entity);
    }

    private void Prune()
    {
        _stale.Clear();
        foreach (var uid in _handled)
        {
            if (TerminatingOrDeleted(uid))
                _stale.Add(uid);
        }

        foreach (var uid in _stale)
        {
            _handled.Remove(uid);
            _echoes.Remove(uid);
        }

        _globalRequests.RemoveWhere(uid => TerminatingOrDeleted(uid));

        if (_echoCooldowns.Count > 64)
            _echoCooldowns.Clear();
    }

    private static bool HasEchoes(AcousticSpace space)
    {
        return space is AcousticSpace.LargeRoom or AcousticSpace.Hall or AcousticSpace.Hangar
            or AcousticSpace.LongCorridor or AcousticSpace.Cave or AcousticSpace.CaveTunnel;
    }

    private static bool IsLoud(string fileName)
    {
        if (string.IsNullOrEmpty(fileName))
            return false;

        foreach (var marker in LoudSounds)
        {
            if (fileName.Contains(marker, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static Vector2[] BuildDirections()
    {
        var directions = new Vector2[RayCount];
        for (var i = 0; i < RayCount; i++)
        {
            var angle = MathF.Tau * i / RayCount;
            directions[i] = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        }

        return directions;
    }

    private readonly record struct PendingEcho(TimeSpan Time, string FileName, MapCoordinates Position, AudioParams Params);
}
