using Content.Shared._BlackM.Vehicles.Helicopter;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Vehicles.Helicopter;

public sealed partial class BMHelicopterSoundSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private BMHelicopterSystem _heli = default!;

    private const float SilentDb = -60f;

    private const float CrewHighGain = 0.45f;

    private EntityUid? _cabinStream;
    private EntityUid? _cabinGrid;

    private EntityUid? _windStream;
    private EntityUid? _windGrid;

    private readonly Dictionary<EntityUid, EntityUid?> _streams = new();
    private readonly Dictionary<EntityUid, EntityUid?> _flightStreams = new();
    private readonly List<EntityUid> _toStop = new();

    public override void Initialize()
    {
        base.Initialize();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        foreach (var stream in _streams.Values)
        {
            StopStream(stream);
        }

        _streams.Clear();
        foreach (var stream in _flightStreams.Values)
        {
            StopStream(stream);
        }

        _flightStreams.Clear();
        StopCabin();
        StopWind();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        _toStop.Clear();
        foreach (var uid in _streams.Keys)
        {
            if (TerminatingOrDeleted(uid)
                || !TryComp<BMHelicopterComponent>(uid, out var comp)
                || !Running(comp)
                || Transform(uid).MapID == MapId.Nullspace)
            {
                _toStop.Add(uid);
            }
        }

        foreach (var uid in _flightStreams.Keys)
        {
            if (!_toStop.Contains(uid)
                && (TerminatingOrDeleted(uid)
                    || !TryComp<BMHelicopterComponent>(uid, out var comp)
                    || !Running(comp)
                    || Transform(uid).MapID == MapId.Nullspace))
            {
                _toStop.Add(uid);
            }
        }

        foreach (var uid in _toStop)
        {
            if (_streams.Remove(uid, out var stream))
                StopStream(stream);
            if (_flightStreams.Remove(uid, out var flight))
                StopStream(flight);
        }

        var query = EntityQueryEnumerator<BMHelicopterComponent>();
        while (query.MoveNext(out var uid, out var heli))
        {
            if (!Running(heli) || heli.LoopSound == null || Transform(uid).MapID == MapId.Nullspace)
                continue;

            UpdateFlightLayer(uid, heli);

            if (_streams.TryGetValue(uid, out var existing))
            {
                UpdateVolume(uid, heli, existing);
                continue;
            }

            var audioParams = AudioParams.Default
                .WithLoop(true)
                .WithVolume(heli.LoopVolume)
                .WithMaxDistance(heli.LoopRange);
            var stream = _audio.PlayEntity(heli.LoopSound, Filter.Local(), uid, false, audioParams)?.Entity;
            _streams[uid] = stream;
            UpdateVolume(uid, heli, stream);
        }

        UpdateCabin();
        UpdateWind();
    }

    private void UpdateFlightLayer(EntityUid uid, BMHelicopterComponent heli)
    {
        if (heli.FlightLoopSound == null)
            return;

        if (!_flightStreams.TryGetValue(uid, out var stream) || stream == null || !Exists(stream.Value))
        {
            var audioParams = AudioParams.Default
                .WithLoop(true)
                .WithVolume(SilentDb)
                .WithMaxDistance(heli.FlightLoopRange);
            stream = _audio.PlayEntity(heli.FlightLoopSound, Filter.Local(), uid, false, audioParams)?.Entity;
            _flightStreams[uid] = stream;
        }

        if (stream == null)
            return;

        var now = _timing.CurTime;
        var lift = SharedBMHelicopterSystem.GetLift(heli, now);
        var highness = SharedBMHelicopterSystem.GetHighness(heli, now);
        var gain = lift * (_heli.IsLocalCrew(uid)
            ? 1f - (1f - CrewHighGain) * highness
            : 1f - highness);

        var volume = gain <= 0.001f ? SilentDb : heli.FlightLoopVolume + 20f * MathF.Log10(gain);
        _audio.SetVolume(stream, volume);
    }

    private void UpdateWind()
    {
        EntityUid? grid = null;
        BMHelicopterInteriorComponent? interior = null;
        if (_player.LocalEntity is { } local
            && Transform(local).GridUid is { } gridUid
            && TryComp(gridUid, out interior)
            && interior.JumpReady
            && interior.WindSound != null)
        {
            grid = gridUid;
        }

        if (grid == _windGrid && (grid == null || _windStream != null && Exists(_windStream.Value)))
            return;

        StopWind();
        if (grid == null || interior?.WindSound == null)
            return;

        _windGrid = grid;
        var audioParams = AudioParams.Default.WithLoop(true).WithVolume(interior.LoopVolume - 2f);
        _windStream = _audio.PlayGlobal(interior.WindSound, Filter.Local(), false, audioParams)?.Entity;
    }

    private void StopWind()
    {
        StopStream(_windStream);
        _windStream = null;
        _windGrid = null;
    }

    private void UpdateCabin()
    {
        EntityUid? grid = null;
        BMHelicopterInteriorComponent? interior = null;
        if (_player.LocalEntity is { } local
            && Transform(local).GridUid is { } gridUid
            && TryComp(gridUid, out interior)
            && SharedBMHelicopterSystem.IsRunning(interior.State)
            && interior.LoopSound != null)
        {
            grid = gridUid;
        }

        if (grid == _cabinGrid && (grid == null || _cabinStream != null && Exists(_cabinStream.Value)))
            return;

        StopCabin();
        if (grid == null || interior?.LoopSound == null)
            return;

        _cabinGrid = grid;
        var audioParams = AudioParams.Default.WithLoop(true).WithVolume(interior.LoopVolume);
        _cabinStream = _audio.PlayGlobal(interior.LoopSound, Filter.Local(), false, audioParams)?.Entity;
    }

    private void StopCabin()
    {
        StopStream(_cabinStream);
        _cabinStream = null;
        _cabinGrid = null;
    }

    private void UpdateVolume(EntityUid uid, BMHelicopterComponent heli, EntityUid? stream)
    {
        if (stream == null || !Exists(stream.Value))
            return;

        var highness = SharedBMHelicopterSystem.GetHighness(heli, _timing.CurTime);
        var gain = _heli.IsLocalCrew(uid)
            ? 1f - (1f - CrewHighGain) * highness
            : 1f - highness;

        var volume = gain <= 0.001f ? SilentDb : heli.LoopVolume + 20f * MathF.Log10(gain);
        _audio.SetVolume(stream, volume);
    }

    private static bool Running(BMHelicopterComponent heli)
    {
        return SharedBMHelicopterSystem.IsRunning(heli.State);
    }

    private void StopStream(EntityUid? stream)
    {
        if (stream != null && Exists(stream.Value))
            _audio.Stop(stream);
    }
}
