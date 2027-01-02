using System.Numerics;
using Content.Shared._BlackM.Announcement;
using Robust.Client.Audio;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Sources;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Announcement;

public sealed partial class AnnouncementSpeakerSystem : SharedAnnouncementSpeakerSystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;

    private const string PresetId = "BlackMAnnouncementSpeaker";
    private const string ActiveLayer = "active";
    private const string HornLayer = "horn";
    private const int MaxSpeakers = 4;
    private const float SoundSpeed = 80f;
    private const float FrontOffset = 0.6f;
    private const float ReferenceDistance = 2.5f;
    private const float KeepMargin = 3f;
    private const float VisualRange = 24f;
    private const float DistantVolume = -17f;
    private const float DistantOcclusion = 3.5f;
    private const float EndBuffer = 0.1f;
    private const float StartWindow = 0.05f;
    private const float ShakeRate = 24f;
    private const float Pixel = 1f / 32f;

    private static readonly TimeSpan ScanInterval = TimeSpan.FromSeconds(0.2);

    private readonly List<Announcement> _announcements = new();
    private readonly List<SpeakerTarget> _speakers = new();
    private readonly HashSet<EntityUid> _seen = new();
    private readonly HashSet<EntityUid> _visible = new();
    private readonly HashSet<EntityUid> _nextVisible = new();
    private readonly List<EntityUid> _removed = new();
    private MapId _scanMap = MapId.Nullspace;
    private TimeSpan _nextScan;
    private EntityUid? _auxiliary;
    private EntityUid? _effect;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<AnnouncementSpeakerSoundEvent>(OnSound);
        _proto.PrototypesReloaded += OnPrototypesReloaded;
    }

    public override void Shutdown()
    {
        _proto.PrototypesReloaded -= OnPrototypesReloaded;

        foreach (var announcement in _announcements)
        {
            Stop(announcement);
        }

        _announcements.Clear();
        ClearVisible();
        DeleteEffect();
        base.Shutdown();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<AudioPresetPrototype>())
            DeleteEffect();
    }

    private void OnSound(AnnouncementSpeakerSoundEvent ev)
    {
        var length = (float) _audio.GetAudioLength(ev.Sound).TotalSeconds;
        if (length <= EndBuffer)
            return;

        var now = _timing.RealTime;
        _announcements.Add(new Announcement(ev.Sound, ev.Params.WithLoop(false).WithPlayOffset(0f), now, length, ev.Maps));

        Scan();
        _nextScan = now + ScanInterval;
        UpdateAnnouncements(now);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_announcements.Count == 0)
        {
            if (_visible.Count > 0)
                ClearVisible();

            return;
        }

        var now = _timing.RealTime;
        if (now >= _nextScan)
        {
            _nextScan = now + ScanInterval;
            Scan();
        }

        UpdateAnnouncements(now);

        if (_announcements.Count == 0)
        {
            ClearVisible();
            return;
        }

        Shake(now);
    }

    private void Scan()
    {
        _speakers.Clear();
        _nextVisible.Clear();

        var listener = _eye.CurrentEye.Position;
        _scanMap = listener.MapId;

        if (listener.MapId != MapId.Nullspace)
        {
            var query = EntityQueryEnumerator<AnnouncementSpeakerComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var speaker, out var xform))
            {
                if (xform.MapID != listener.MapId)
                    continue;

                var distance = (_transform.GetWorldPosition(xform) - listener.Position).Length();
                if (distance <= VisualRange)
                    _nextVisible.Add(uid);

                if (distance <= speaker.Range + KeepMargin)
                    _speakers.Add(new SpeakerTarget(uid, distance, speaker.Volume, speaker.Range));
            }

            _speakers.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        }

        foreach (var uid in _visible)
        {
            if (!_nextVisible.Contains(uid))
                ResetSpeaker(uid);
        }

        foreach (var uid in _nextVisible)
        {
            if (!_visible.Contains(uid))
                SetActive(uid, true);
        }

        _visible.Clear();
        _visible.UnionWith(_nextVisible);
    }

    private void UpdateAnnouncements(TimeSpan now)
    {
        if (_player.LocalSession is not { } session)
            return;

        for (var i = _announcements.Count - 1; i >= 0; i--)
        {
            var announcement = _announcements[i];
            var elapsed = (float) (now - announcement.Start).TotalSeconds;

            if (elapsed >= announcement.Length)
            {
                Stop(announcement);
                _announcements.RemoveAt(i);
                continue;
            }

            Update(announcement, elapsed, session);
        }
    }

    private void Update(Announcement announcement, float elapsed, ICommonSession session)
    {
        if (_scanMap == MapId.Nullspace || !announcement.Maps.Contains(GetNetEntity(_map.GetMapOrInvalid(_scanMap))))
        {
            StopSpeakers(announcement);
            EnsureFallback(announcement, elapsed, false, session);
            return;
        }

        UpdateSpeakers(announcement, elapsed, session);

        if (announcement.Speakers.Count > 0)
            StopFallback(announcement);
        else
            EnsureFallback(announcement, elapsed, true, session);
    }

    private void UpdateSpeakers(Announcement announcement, float elapsed, ICommonSession session)
    {
        _seen.Clear();

        var nearest = -1f;
        foreach (var speaker in _speakers)
        {
            if (speaker.Distance <= speaker.Range)
            {
                nearest = speaker.Distance;
                break;
            }
        }

        foreach (var speaker in _speakers)
        {
            if (TerminatingOrDeleted(speaker.Uid))
                continue;

            if (!announcement.Speakers.TryGetValue(speaker.Uid, out var stream))
            {
                if (speaker.Distance > speaker.Range || _seen.Count >= MaxSpeakers)
                    continue;

                var delay = elapsed < StartWindow && nearest >= 0f ? (speaker.Distance - nearest) / SoundSpeed : 0f;
                stream = new SpeakerStream(delay, null);
            }

            _seen.Add(speaker.Uid);
            announcement.Speakers[speaker.Uid] = EnsureStream(announcement, speaker, stream, elapsed, session);
        }

        _removed.Clear();
        foreach (var (uid, stream) in announcement.Speakers)
        {
            if (_seen.Contains(uid))
                continue;

            StopAudio(stream.Audio);
            _removed.Add(uid);
        }

        foreach (var uid in _removed)
        {
            announcement.Speakers.Remove(uid);
        }
    }

    private SpeakerStream EnsureStream(Announcement announcement, SpeakerTarget speaker, SpeakerStream stream, float elapsed,
        ICommonSession session)
    {
        if (stream.Audio is { } existing && Exists(existing))
            return stream;

        if (elapsed < stream.Begin)
            return stream with { Audio = null };

        var offset = elapsed - stream.Begin;
        if (offset > announcement.Length - EndBuffer)
            return stream with { Audio = null };

        var xform = Transform(speaker.Uid);
        var front = xform.LocalRotation.RotateVec(new Vector2(0f, -FrontOffset));
        var audioParams = announcement.Params
            .WithVolume(announcement.Params.Volume + speaker.Volume)
            .WithMaxDistance(speaker.Range + KeepMargin)
            .WithReferenceDistance(ReferenceDistance)
            .WithPlayOffset(offset);

        var played = _audio.PlayStatic(announcement.Sound, session, xform.Coordinates.Offset(front), audioParams);
        if (played is not { } result)
            return stream with { Audio = null };

        ApplyEffect(result.Entity, result.Component);
        return stream with { Audio = result.Entity };
    }

    private void EnsureFallback(Announcement announcement, float elapsed, bool muffled, ICommonSession session)
    {
        if (announcement.Fallback is { } existing && Exists(existing) && announcement.FallbackMuffled == muffled)
            return;

        StopFallback(announcement);
        if (elapsed > announcement.Length - EndBuffer)
            return;

        var audioParams = announcement.Params.WithPlayOffset(elapsed);
        if (muffled)
            audioParams = audioParams.WithVolume(audioParams.Volume + DistantVolume);

        var played = _audio.PlayGlobal(announcement.Sound, session, audioParams);
        if (played is not { } result)
            return;

        announcement.Fallback = result.Entity;
        announcement.FallbackMuffled = muffled;

        if (!muffled)
            return;

        IAudioSource source = result.Component;
        source.Occlusion = DistantOcclusion;
        ApplyEffect(result.Entity, result.Component);
    }

    private void Stop(Announcement announcement)
    {
        StopSpeakers(announcement);
        StopFallback(announcement);
    }

    private void StopSpeakers(Announcement announcement)
    {
        foreach (var stream in announcement.Speakers.Values)
        {
            StopAudio(stream.Audio);
        }

        announcement.Speakers.Clear();
    }

    private void StopFallback(Announcement announcement)
    {
        StopAudio(announcement.Fallback);
        announcement.Fallback = null;
    }

    private void StopAudio(EntityUid? audio)
    {
        if (audio is { } uid && !TerminatingOrDeleted(uid))
            _audio.Stop(uid);
    }

    private void Shake(TimeSpan now)
    {
        var time = (float) now.TotalSeconds;
        var step = (int) (time * ShakeRate);

        foreach (var uid in _visible)
        {
            if (TerminatingOrDeleted(uid) || !TryComp<SpriteComponent>(uid, out var sprite))
                continue;

            if (!_sprite.LayerMapTryGet((uid, sprite), HornLayer, out var layer, false))
                continue;

            var seed = uid.Id * 0.618034f;
            var voice = MathF.Sin(time * 9.7f + seed * 5f) * 0.6f + MathF.Sin(time * 3.3f + seed * 2f) * 0.4f;
            var hash = Hash(uid.Id, step);

            var offset = Vector2.Zero;
            if (voice > 0.35f)
                offset = new Vector2((int) (hash % 3) - 1, (int) (hash / 3 % 3) - 1) * Pixel;
            else if (voice > -0.15f)
                offset = new Vector2(0f, hash % 2 == 0 ? Pixel : 0f);

            _sprite.LayerSetOffset((uid, sprite), layer, offset);
        }
    }

    private static uint Hash(int id, int step)
    {
        unchecked
        {
            var hash = (uint) id * 73856093u ^ (uint) step * 19349663u;
            hash ^= hash >> 13;
            hash *= 0x5bd1e995u;
            hash ^= hash >> 15;
            return hash;
        }
    }

    private void ClearVisible()
    {
        foreach (var uid in _visible)
        {
            ResetSpeaker(uid);
        }

        _visible.Clear();
    }

    private void ResetSpeaker(EntityUid uid)
    {
        SetActive(uid, false);

        if (TerminatingOrDeleted(uid) || !TryComp<SpriteComponent>(uid, out var sprite))
            return;

        if (_sprite.LayerMapTryGet((uid, sprite), HornLayer, out var layer, false))
            _sprite.LayerSetOffset((uid, sprite), layer, Vector2.Zero);
    }

    private void SetActive(EntityUid uid, bool active)
    {
        if (TerminatingOrDeleted(uid) || !TryComp<SpriteComponent>(uid, out var sprite))
            return;

        if (_sprite.LayerMapTryGet((uid, sprite), ActiveLayer, out var layer, false))
            _sprite.LayerSetVisible((uid, sprite), layer, active);
    }

    private void ApplyEffect(EntityUid uid, AudioComponent audio)
    {
        if (GetAuxiliary() is { } auxiliary)
            _audio.SetAuxiliary(uid, audio, auxiliary);
    }

    private EntityUid? GetAuxiliary()
    {
        if (_auxiliary is { } existing && !TerminatingOrDeleted(existing))
            return existing;

        DeleteEffect();
        if (!_proto.TryIndex<AudioPresetPrototype>(PresetId, out var preset))
            return null;

        var auxiliary = _audio.CreateAuxiliary();
        var effect = _audio.CreateEffect();
        _audio.SetEffectPreset(effect.Entity, effect.Component, preset);
        _audio.SetEffect(auxiliary.Entity, auxiliary.Component, effect.Entity);

        _auxiliary = auxiliary.Entity;
        _effect = effect.Entity;
        return _auxiliary;
    }

    private void DeleteEffect()
    {
        if (_auxiliary is { } auxiliary && !TerminatingOrDeleted(auxiliary))
            QueueDel(auxiliary);

        if (_effect is { } effect && !TerminatingOrDeleted(effect))
            QueueDel(effect);

        _auxiliary = null;
        _effect = null;
    }

    private sealed class Announcement(ResolvedSoundSpecifier sound, AudioParams audioParams, TimeSpan start, float length,
        List<NetEntity> maps)
    {
        public readonly HashSet<NetEntity> Maps = new(maps);
        public readonly ResolvedSoundSpecifier Sound = sound;
        public readonly AudioParams Params = audioParams;
        public readonly TimeSpan Start = start;
        public readonly float Length = length;
        public readonly Dictionary<EntityUid, SpeakerStream> Speakers = new();
        public EntityUid? Fallback;
        public bool FallbackMuffled;
    }

    private readonly record struct SpeakerTarget(EntityUid Uid, float Distance, float Volume, float Range);

    private readonly record struct SpeakerStream(float Begin, EntityUid? Audio);
}
