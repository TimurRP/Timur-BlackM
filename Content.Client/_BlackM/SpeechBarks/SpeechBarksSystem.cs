using System.Linq;
using Content.Client._BlackM.Acoustics;
using Content.Shared._BlackM.CCVar;
using Content.Shared._BlackM.SpeechBarks;
using Robust.Client.Audio;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.SpeechBarks;

public sealed record BarkVoice(SoundSpecifier Sound, float Pitch, float Variation, float Speed, BarkMode Mode);

public sealed partial class SpeechBarksSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private RoomAcousticsSystem _acoustics = default!;

    private const float BaseVolume = -6f;
    private const float WhisperVolume = -6f;
    private const float NormalHearingDistance = 10f;
    private const float WhisperHearingDistance = 5f;
    private const float MaxCueDuration = 0.28f;
    private const float MaxCueLateness = 0.12f;
    private const float MinCueDuration = 0.01f;
    private const int MaxSpeechCues = (int) (SpeechBarkTimeline.MaxTotalDuration / SpeechBarkTimeline.MinCueGap) + 2;

    private float _volume;
    private bool _clientEnabled;
    private bool _serverEnabled;

    private readonly Dictionary<EntityUid, SpeechChannel> _channels = new();
    private readonly List<EntityUid> _staleChannels = new();
    private readonly HashSet<string> _invalidSounds = new();
    private ActivePreview? _preview;

    public override void Initialize()
    {
        base.Initialize();

        _cfg.OnValueChanged(BlackMCVars.BarksVolume, OnVolumeChanged, true);
        _cfg.OnValueChanged(BlackMCVars.ReplaceTTSWithBarks, OnClientEnabledChanged, true);
        _cfg.OnValueChanged(BlackMCVars.BarksEnabled, OnServerEnabledChanged, true);

        SubscribeNetworkEvent<PlaySpeechBarksEvent>(OnPlaySpeechBarks);
    }

    public override void Shutdown()
    {
        _cfg.UnsubValueChanged(BlackMCVars.BarksVolume, OnVolumeChanged);
        _cfg.UnsubValueChanged(BlackMCVars.ReplaceTTSWithBarks, OnClientEnabledChanged);
        _cfg.UnsubValueChanged(BlackMCVars.BarksEnabled, OnServerEnabledChanged);

        StopAllSpeech();
        _channels.Clear();
        _staleChannels.Clear();
        _invalidSounds.Clear();
        if (_preview is { } preview)
            StopCue(preview.Playback);
        _preview = null;

        base.Shutdown();
    }

    private void OnVolumeChanged(float value)
    {
        _volume = float.IsFinite(value) ? MathF.Max(0f, value) : 0f;
        if (_volume > 0f)
            return;

        StopAllSpeech();
        if (_preview is { } preview)
            StopCue(preview.Playback);
    }

    private void OnClientEnabledChanged(bool value)
    {
        _clientEnabled = value;
        if (!Enabled)
            StopAllSpeech();
    }

    private void OnServerEnabledChanged(bool value)
    {
        _serverEnabled = value;
        if (!value)
        {
            StopAllSpeech();
            StopPreview();
        }
    }

    public bool Enabled => _clientEnabled && _serverEnabled;

    public bool ExpectsVoice(EntityUid uid)
    {
        return Enabled && HasComp<SpeechBarksComponent>(uid);
    }

    public BarkData? GetSpeakerData(EntityUid uid)
    {
        return TryComp<SpeechBarksComponent>(uid, out var comp) ? comp.Data : null;
    }

    private bool ValidSpeaker(EntityUid source)
    {
        return !TerminatingOrDeleted(source) &&
               TryComp(source, out TransformComponent? speaker) &&
               speaker.MapID != MapId.Nullspace &&
               _player.LocalEntity is { } listener &&
               TryComp(listener, out TransformComponent? local) &&
               speaker.MapID == local.MapID;
    }

    private void OnPlaySpeechBarks(PlaySpeechBarksEvent ev)
    {
        if (!Enabled || !TryGetEntity(ev.Source, out var source) || !ValidSpeaker(source.Value))
            return;

        if (!_channels.TryGetValue(source.Value, out var channel))
        {
            channel = new SpeechChannel();
            _channels.Add(source.Value, channel);
        }

        if (ev.Sequence <= channel.Sequence)
            return;

        channel.Sequence = ev.Sequence;
        CancelSpeech(channel);

        if (_volume <= 0f || !float.IsFinite(ev.Duration) || ev.Duration <= 0f || ev.Cues.Length == 0)
            return;

        var duration = MathF.Min(ev.Duration, SpeechBarkTimeline.MaxTotalDuration);
        var cues = ev.Cues
            .Where(cue => float.IsFinite(cue.Time) && cue.Time >= 0f && cue.Time <= duration && cue.Index >= 0)
            .OrderBy(cue => cue.Time)
            .Take(MaxSpeechCues)
            .ToArray();

        if (cues.Length == 0)
            return;

        var voice = new BarkVoice(ev.Sound, ev.Pitch, ev.Variation, ev.Speed, ev.Mode);
        channel.Speech = new ActiveSpeech(voice, cues, _timing.RealTime, PlaybackDuration(duration), ev.IsWhisper);
    }

    private static float PlaybackDuration(float duration)
        => MathF.Min(SpeechBarkTimeline.MaxTotalDuration, duration + MaxCueDuration);

    private void TryPlayCue(BarkPlayback playback, EntityUid? source, BarkVoice voice, BarkCue cue, bool whisper,
        TimeSpan now, float remaining)
    {
        if (playback.Audio != null || remaining < MinCueDuration || _volume <= 0f ||
            _player.LocalSession is not { } session)
            return;

        if (source is { } speaker && !ValidSpeaker(speaker))
            return;

        var variationAmount = float.IsFinite(voice.Variation)
            ? Math.Clamp(voice.Variation, BarkData.MinVariation, BarkData.MaxVariation)
            : BarkData.DefaultVariation;
        var variation = variationAmount > 0f ? _random.NextFloat(-variationAmount, variationAmount) : 0f;
        var basePitch = float.IsFinite(voice.Pitch) ? Math.Clamp(voice.Pitch, 0.2f, 4f) : BarkData.DefaultPitch;
        var shift = float.IsFinite(cue.PitchShift) ? Math.Clamp(cue.PitchShift, -0.25f, 0.35f) : 0f;
        var pitch = Math.Clamp(basePitch * (1f + shift) * (1f + variation), 0.2f, 4f);

        ResolvedSoundSpecifier sound;
        float sampleLength;
        try
        {
            sound = _audio.ResolveSound(voice.Sound);
            sampleLength = (float) _audio.GetAudioLength(sound).TotalSeconds;
        }
        catch (Exception exception)
        {
            var key = voice.Sound.ToString() ?? string.Empty;
            if (_invalidSounds.Add(key))
                Log.Warning($"Invalid speech bark sound {key}: {exception.Message}");
            return;
        }

        if (!float.IsFinite(sampleLength) || sampleLength <= 0f)
            return;

        var length = MathF.Min(sampleLength / pitch, MathF.Min(MaxCueDuration, remaining));
        if (length < MinCueDuration)
            return;

        var volume = BaseVolume + SharedAudioSystem.GainToVolume(_volume);
        if (whisper)
            volume += WhisperVolume;

        var local = source != null && source == _player.LocalEntity;
        if (source is { } speakerUid && !local)
            volume += _acoustics.GetVoiceMuffle(speakerUid);

        var audioParams = AudioParams.Default
            .WithPitchScale(pitch)
            .WithVolume(volume)
            .WithLoop(false)
            .WithMaxDistance(whisper ? WhisperHearingDistance : NormalHearingDistance);

        var played = source == null || local
            ? _audio.PlayGlobal(sound, session, audioParams)
            : _audio.PlayEntity(sound, session, source.Value, audioParams);

        if (played is not { } result)
            return;

        if (local)
            _acoustics.AttachGlobal(result.Entity);

        playback.Audio = result.Entity;
        playback.EndsAt = now + TimeSpan.FromSeconds(length);
        if (TryComp<TimedDespawnComponent>(result.Entity, out var despawn))
            despawn.Lifetime = MathF.Min(despawn.Lifetime, length);
    }

    private void StopCue(BarkPlayback playback)
    {
        var audio = playback.Audio;
        playback.Audio = null;
        if (audio is not { } uid || TerminatingOrDeleted(uid) || !TryComp<AudioComponent>(uid, out var component))
            return;

        component.StopPlaying();
        _audio.Stop(uid, component);
    }

    private void ExpireCue(BarkPlayback playback, TimeSpan now)
    {
        if (playback.Audio is { } audio && (now >= playback.EndsAt || TerminatingOrDeleted(audio)))
            StopCue(playback);
    }

    private void CancelSpeech(SpeechChannel channel)
    {
        if (channel.Speech is { } speech)
            StopCue(speech.Playback);
        channel.Speech = null;
    }

    private void StopAllSpeech()
    {
        foreach (var channel in _channels.Values)
            CancelSpeech(channel);
    }

    public bool TryResolveSound(BarkData data, out SoundSpecifier sound)
    {
        if (data.Sound != null)
        {
            sound = data.Sound;
            return true;
        }

        if (_proto.TryIndex(data.Proto, out var proto) ||
            _proto.TryIndex<BlackMBarkPrototype>(BarkData.DefaultProto, out proto))
        {
            sound = proto.Sound;
            return true;
        }

        sound = default!;
        return false;
    }

    public void PlayPreview(BarkData data, string text, Action<int>? onReveal = null, Action? onFinished = null)
    {
        StopPreview();

        if (string.IsNullOrWhiteSpace(text) || !TryResolveSound(data, out var sound))
            return;

        var voice = new BarkVoice(sound, data.Pitch, data.Variation, data.Speed, data.Mode);
        var timeline = SpeechBarkTimeline.Build(text, data.Speed, data.Mode);

        _preview = new ActivePreview(voice, timeline, _timing.RealTime, onReveal, onFinished);
    }

    public void StopPreview()
    {
        if (_preview is not { } preview)
            return;

        _preview = null;
        StopCue(preview.Playback);
        preview.OnFinished?.Invoke();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = _timing.RealTime;
        UpdatePreview(now);
        UpdateSpeeches(now);
    }

    private void UpdateSpeeches(TimeSpan now)
    {
        _staleChannels.Clear();
        foreach (var (source, channel) in _channels)
        {
            if (TerminatingOrDeleted(source))
            {
                CancelSpeech(channel);
                _staleChannels.Add(source);
                continue;
            }

            if (channel.Speech is not { } speech)
                continue;

            if (!Enabled || _volume <= 0f || !ValidSpeaker(source))
            {
                CancelSpeech(channel);
                continue;
            }

            var elapsed = (float) (now - speech.Start).TotalSeconds;
            if (elapsed >= speech.Duration)
            {
                CancelSpeech(channel);
                continue;
            }

            ExpireCue(speech.Playback, now);

            var due = -1;
            while (speech.NextCue < speech.Cues.Length &&
                   speech.Cues[speech.NextCue].Time <= elapsed)
            {
                due = speech.NextCue++;
            }

            if (due >= 0 && elapsed - speech.Cues[due].Time <= MaxCueLateness)
            {
                TryPlayCue(speech.Playback, source, speech.Voice, speech.Cues[due], speech.IsWhisper,
                    now, speech.Duration - elapsed);
            }

            if (speech.NextCue >= speech.Cues.Length && speech.Playback.Audio == null)
                CancelSpeech(channel);
        }

        foreach (var source in _staleChannels)
            _channels.Remove(source);
    }

    private void UpdatePreview(TimeSpan now)
    {
        if (_preview is not { } preview)
            return;

        if (_player.LocalSession == null)
        {
            StopPreview();
            return;
        }

        var elapsed = (float) (now - preview.Start).TotalSeconds;
        var timeline = preview.Timeline;
        var duration = PlaybackDuration(timeline.Duration);

        var revealed = timeline.RevealedAt(elapsed);
        if (revealed != preview.Revealed)
        {
            preview.Revealed = revealed;
            preview.OnReveal?.Invoke(revealed);
            if (_preview != preview)
                return;
        }

        ExpireCue(preview.Playback, now);
        var due = -1;
        while (preview.NextCue < timeline.Cues.Count && timeline.Cues[preview.NextCue].Time <= elapsed)
        {
            due = preview.NextCue++;
        }

        if (due >= 0 && elapsed < duration && elapsed - timeline.Cues[due].Time <= MaxCueLateness)
            TryPlayCue(preview.Playback, null, preview.Voice, timeline.Cues[due], false, now, duration - elapsed);

        if (elapsed >= duration || elapsed >= timeline.Duration && preview.NextCue >= timeline.Cues.Count && preview.Playback.Audio == null)
        {
            _preview = null;
            StopCue(preview.Playback);
            if (preview.Revealed != timeline.Length)
                preview.OnReveal?.Invoke(timeline.Length);
            preview.OnFinished?.Invoke();
        }
    }

    public static List<BlackMBarkPrototype> GetSelectableBarks(IPrototypeManager proto)
    {
        return proto.EnumeratePrototypes<BlackMBarkPrototype>()
            .Where(b => b.RoundStart)
            .OrderBy(b => Robust.Shared.Localization.Loc.GetString(b.Name).ToLowerInvariant())
            .ToList();
    }

    private sealed class BarkPlayback
    {
        public EntityUid? Audio;
        public TimeSpan EndsAt;
    }

    private sealed class SpeechChannel
    {
        public ulong Sequence;
        public ActiveSpeech? Speech;
    }

    private sealed class ActiveSpeech
    {
        public readonly BarkVoice Voice;
        public readonly BarkCue[] Cues;
        public readonly TimeSpan Start;
        public readonly float Duration;
        public readonly bool IsWhisper;
        public readonly BarkPlayback Playback = new();

        public int NextCue;

        public ActiveSpeech(BarkVoice voice, BarkCue[] cues, TimeSpan start, float duration, bool isWhisper)
        {
            Voice = voice;
            Cues = cues;
            Start = start;
            Duration = duration;
            IsWhisper = isWhisper;
        }
    }

    private sealed class ActivePreview
    {
        public readonly BarkVoice Voice;
        public readonly SpeechBarkTimeline Timeline;
        public readonly TimeSpan Start;
        public readonly Action<int>? OnReveal;
        public readonly Action? OnFinished;
        public readonly BarkPlayback Playback = new();

        public int NextCue;
        public int Revealed = -1;

        public ActivePreview(BarkVoice voice, SpeechBarkTimeline timeline, TimeSpan start, Action<int>? onReveal, Action? onFinished)
        {
            Voice = voice;
            Timeline = timeline;
            Start = start;
            OnReveal = onReveal;
            OnFinished = onFinished;
        }
    }
}
