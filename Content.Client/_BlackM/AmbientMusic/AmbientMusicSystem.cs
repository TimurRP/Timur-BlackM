using System.Linq;
using Content.Client.Audio;
using Content.Client.Gameplay;
using Content.Client._BlackM.CritCrawl;
using Content.Shared._BlackM.CCVar;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Robust.Client.Audio;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.State;
using Robust.Shared.Audio.Sources;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.AmbientMusic;

public sealed partial class AmbientMusicSystem : EntitySystem
{
    private static readonly ResPath SoundDirectory = new("/Audio/_BlackM/Ambient/Sectors");
    private const float TrackVolumeDb = -13f;
    private const float FadeInSeconds = 5f;
    private const float FadeOutSeconds = 7f;
    private const float DisableFadeSeconds = 0.65f;
    private const float PolicyCheckInterval = 0.5f;
    private static readonly float TrackGain = SharedAudioSystem.VolumeToGain(TrackVolumeDb);

    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IAudioManager _audio = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IStateManager _state = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ContentAudioSystem _stockAudio = default!;
    [Dependency] private CritCrawlHearingSystem _hearing = default!;

    private readonly List<ResPath> _tracks = new();
    private readonly List<ResPath> _bag = new();
    private ResPath? _lastTrack;
    private IAudioSource? _source;
    private AudioStream? _buffer;
    private float _waitSeconds = -1f;
    private float _trackSeconds;
    private float _optionFade = 1f;
    private float _musicVolume;
    private float _nextPolicyCheck;
    private bool _policyAllows = true;
    private bool _checkingPolicy;
    private bool _roundEnded;
    private bool _enabled;

    [ViewVariables] public ResPath? CurrentTrack => _source != null ? _lastTrack : null;
    [ViewVariables] public int TrackCount => _tracks.Count;
    [ViewVariables] public float RemainingWaitSeconds => _waitSeconds;
    [ViewVariables] public float PlaybackGain { get; private set; }
    [ViewVariables] public bool IsInRound => !_roundEnded && _state.CurrentState is GameplayState &&
                                            _player.LocalEntity is { } uid && Exists(uid) && !Terminating(uid);

    public override void Initialize()
    {
        base.Initialize();

        _tracks.AddRange(_resources.ContentFindFiles(SoundDirectory)
            .Where(path => path.Directory == SoundDirectory && path.Extension.Equals("ogg", StringComparison.OrdinalIgnoreCase))
            .OrderBy(path => path.ToString(), StringComparer.Ordinal));

        SubscribeLocalEvent<PlayAmbientMusicEvent>(OnStockMusicStart);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnPlayerDetached);
        SubscribeNetworkEvent<TickerJoinGameEvent>(OnJoinGame);
        SubscribeNetworkEvent<RoundEndMessageEvent>(OnRoundEnd);
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        Subs.CVar(_config, BlackMCVars.SectorsAmbientMusicEnabled, OnEnabledChanged, true);
        Subs.CVar(_config, CCVars.AmbientMusicVolume, OnVolumeChanged, true);
        _state.OnStateChanged += OnStateChanged;
    }

    public override void Shutdown()
    {
        _state.OnStateChanged -= OnStateChanged;
        StopTrack();
        base.Shutdown();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (!IsInRound)
        {
            StopTrack();
            _waitSeconds = -1f;
            return;
        }

        if (_source is { } source)
        {
            UpdateTrack(source, frameTime);
            return;
        }

        if (!_enabled || _musicVolume <= 0f || _tracks.Count == 0)
            return;

        if (_waitSeconds < 0f)
            _waitSeconds = _random.NextFloat(18f, 32f);

        _waitSeconds = MathF.Max(0f, _waitSeconds - frameTime);
        if (_waitSeconds > 0f)
            return;

        if (_stockAudio.NativeAmbientScoreBusy || !CanStartAmbient())
        {
            _waitSeconds = 3f;
            return;
        }

        StartNextTrack();
    }

    private void UpdateTrack(IAudioSource source, float frameTime)
    {
        if (!source.Playing)
        {
            StopTrack();
            _waitSeconds = _random.NextFloat(28f, 55f);
            return;
        }

        _nextPolicyCheck -= frameTime;
        if (_nextPolicyCheck <= 0f)
        {
            _nextPolicyCheck = PolicyCheckInterval;
            _policyAllows = CanStartAmbient();
        }

        var position = source.PlaybackPosition;
        var active = _enabled && _musicVolume > 0f && _policyAllows;
        var step = frameTime / DisableFadeSeconds;
        _optionFade = active ? MathF.Min(1f, _optionFade + step) : MathF.Max(0f, _optionFade - step);
        if (!active && _optionFade <= 0f)
        {
            StopTrack();
            _waitSeconds = _enabled ? 3f : -1f;
            return;
        }

        var fadeIn = SmoothGain(position / FadeInSeconds);
        var fadeOut = SmoothGain((_trackSeconds - position) / FadeOutSeconds);
        PlaybackGain = TrackGain * _musicVolume * MathF.Min(fadeIn, fadeOut) * SmoothGain(_optionFade);
        source.Gain = PlaybackGain;
        if (source.Occlusion != _hearing.FilterStrength)
            source.Occlusion = _hearing.FilterStrength;
    }

    private void StartNextTrack()
    {
        if (_bag.Count == 0)
        {
            _bag.AddRange(_tracks);
            _random.Shuffle(_bag);
            if (_bag.Count > 1 && _bag[^1] == _lastTrack)
                (_bag[0], _bag[^1]) = (_bag[^1], _bag[0]);
        }

        var track = _bag[^1];
        _bag.RemoveAt(_bag.Count - 1);
        _waitSeconds = 5f;

        try
        {
            if (!_resources.TryContentFileRead(track, out var file))
            {
                Log.Warning($"Unable to read ambient track {track}.");
                return;
            }

            using (file)
                _buffer = _audio.LoadAudioOggVorbis(file, track.Filename);
            _trackSeconds = (float) _buffer.Length.TotalSeconds;
            _source = _audio.CreateAudioSource(_buffer);
            if (_source == null)
            {
                StopTrack();
                return;
            }

            _source.Global = true;
            _source.RolloffFactor = 0f;
            _source.Gain = 0f;
            if (_hearing.FilterStrength > 0f)
                _source.Occlusion = _hearing.FilterStrength;
            _source.StartPlaying();
            _lastTrack = track;
            _optionFade = 1f;
            _policyAllows = true;
            _nextPolicyCheck = PolicyCheckInterval;
        }
        catch (Exception e)
        {
            StopTrack();
            Log.Warning($"Unable to play ambient track {track}: {e.Message}");
        }
    }

    private void StopTrack()
    {
        _source?.Dispose();
        _source = null;
        _buffer?.Dispose();
        _buffer = null;
        PlaybackGain = 0f;
    }

    private bool CanStartAmbient()
    {
        _checkingPolicy = true;
        try
        {
            var ev = new PlayAmbientMusicEvent();
            RaiseLocalEvent(ref ev);
            return !ev.Cancelled;
        }
        finally
        {
            _checkingPolicy = false;
        }
    }

    private void OnStockMusicStart(ref PlayAmbientMusicEvent ev)
    {
        if (!_checkingPolicy && _source != null)
            ev.Cancelled = true;
    }

    private void OnEnabledChanged(bool value)
    {
        var wasEnabled = _enabled;
        _enabled = value;
        if (value && !wasEnabled && _source == null && IsInRound)
            _waitSeconds = _random.NextFloat(4f, 8f);
    }

    private void OnVolumeChanged(float value)
    {
        _musicVolume = float.IsFinite(value) ? MathF.Max(0f, value) : 0f;
    }

    private void OnPlayerDetached(LocalPlayerDetachedEvent ev)
    {
        StopTrack();
        _waitSeconds = -1f;
    }

    private void OnJoinGame(TickerJoinGameEvent ev)
    {
        _roundEnded = false;
        _waitSeconds = -1f;
    }

    private void OnRoundEnd(RoundEndMessageEvent ev)
    {
        _roundEnded = true;
        StopTrack();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _roundEnded = true;
        StopTrack();
    }

    private void OnStateChanged(StateChangedEventArgs ev)
    {
        _roundEnded = ev.NewState is not GameplayState;
        if (_roundEnded)
            StopTrack();
        _waitSeconds = -1f;
    }

    private static float SmoothGain(float value)
    {
        var t = Math.Clamp(value, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
