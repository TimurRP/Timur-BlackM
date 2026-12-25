using Content.Shared.Mobs.Systems;
using Robust.Client.Audio;
using Robust.Client.Player;
using Robust.Shared.Audio.Components;

namespace Content.Client._BlackM.CritCrawl;

public sealed partial class CritCrawlHearingSystem : EntitySystem
{
    [Dependency] private IAudioManager _audio = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private MobStateSystem _mobs = default!;

    private readonly Dictionary<EntityUid, (float Base, float Applied)> _filters = new();
    private readonly List<EntityUid> _removed = new();
    private float? _appliedGain;
    private float _baseGain;
    private float _amount;
    private EntityUid? _listener;

    public float FilterStrength => _amount * 2f;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(AudioSystem));
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var entity = _players.LocalEntity;
        var critical = entity is { } listener && _mobs.IsCritical(listener);
        if (entity != _listener)
        {
            _listener = entity;
            if (!critical)
                _amount = 0f;
        }

        _amount = critical
            ? MathF.Min(1f, _amount + frameTime / 0.20f)
            : MathF.Max(0f, _amount - frameTime / 0.35f);
        if (_amount == 0f)
        {
            RestoreAudio();
            return;
        }

        var gain = _audio.BaseGain;
        if (_appliedGain is not { } applied || gain != applied)
            _baseGain = gain;
        var targetGain = _baseGain * (1f - 0.4f * _amount);
        if (gain != targetGain)
            _audio.SetMasterGain(targetGain);
        _appliedGain = targetGain;

        _removed.Clear();
        foreach (var (uid, _) in _filters)
        {
            if (!TryComp<AudioComponent>(uid, out _) || Terminating(uid))
                _removed.Add(uid);
        }
        foreach (var uid in _removed)
            _filters.Remove(uid);

        var query = AllEntityQuery<AudioComponent>();
        while (query.MoveNext(out var uid, out var audio))
        {
            if (Terminating(uid))
                continue;

            var current = audio.Occlusion;
            var baseline = _filters.TryGetValue(uid, out var prior) && current == prior.Applied
                ? prior.Base
                : current;
            var filtered = baseline + FilterStrength;
            if (current != filtered)
                audio.Occlusion = filtered;
            _filters[uid] = (baseline, filtered);
        }
    }

    private void RestoreAudio()
    {
        if (_appliedGain is { } applied && _audio.BaseGain == applied)
            _audio.SetMasterGain(_baseGain);
        _appliedGain = null;

        foreach (var (uid, filter) in _filters)
        {
            if (!Terminating(uid) && TryComp<AudioComponent>(uid, out var audio) &&
                audio.Occlusion == filter.Applied)
                audio.Occlusion = filter.Base;
        }
        _filters.Clear();
    }

    public override void Shutdown()
    {
        RestoreAudio();
        base.Shutdown();
    }
}
