using System.Linq;
using Content.Server.Chat.Systems;
using Content.Shared._BlackM.CCVar;
using Content.Shared._BlackM.SpeechBarks;
using Content.Shared.Chat;
using Robust.Shared.Audio;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.SpeechBarks;

public sealed partial class SpeechBarksSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;

    private bool _enabled;
    private ulong _sequence;

    private readonly Dictionary<EntityUid, GameTick> _suppressed = new();

    public override void Initialize()
    {
        base.Initialize();

        _cfg.OnValueChanged(BlackMCVars.BarksEnabled, OnEnabledChanged, true);

        SubscribeLocalEvent<SpeechBarksComponent, EntitySpokeEvent>(OnEntitySpoke);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _cfg.UnsubValueChanged(BlackMCVars.BarksEnabled, OnEnabledChanged);
    }

    private void OnEnabledChanged(bool value)
    {
        _enabled = value;
    }

    public void SuppressNextBark(EntityUid uid)
    {
        _suppressed[uid] = _timing.CurTick;
    }

    public void ClearBarkSuppression(EntityUid uid)
    {
        _suppressed.Remove(uid);
    }

    private bool ConsumeSuppression(EntityUid uid)
    {
        return _suppressed.Remove(uid, out var tick) && tick == _timing.CurTick;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_suppressed.Count > 0)
            _suppressed.Clear();
    }

    private void OnEntitySpoke(EntityUid uid, SpeechBarksComponent component, EntitySpokeEvent args)
    {
        var suppressed = ConsumeSuppression(uid);
        if (!_enabled)
            return;

        var data = component.Data.Clone();
        if (!suppressed)
        {
            var transformEvent = new TransformSpeakerBarkEvent(uid, data);
            RaiseLocalEvent(uid, transformEvent);
            data = transformEvent.Data;
        }

        if (!TryGetSound(data, out var sound))
            return;

        var speed = SpeechBarkTimeline.NormalizeSpeed(data.Speed);
        var mode = data.Mode < BarkMode.Letters || data.Mode > BarkMode.Words ? BarkData.DefaultMode : data.Mode;
        var pitch = float.IsFinite(data.Pitch) ? Math.Clamp(data.Pitch, 0.2f, 4f) : BarkData.DefaultPitch;
        var variation = float.IsFinite(data.Variation)
            ? Math.Clamp(data.Variation, BarkData.MinVariation, BarkData.MaxVariation)
            : BarkData.DefaultVariation;
        var timeline = suppressed ? SpeechBarkTimeline.Empty : SpeechBarkTimeline.Build(args.Message, speed, mode);
        RaiseNetworkEvent(new PlaySpeechBarksEvent(
                GetNetEntity(uid),
                timeline.Cues.ToArray(),
                sound,
                pitch,
                variation,
                speed,
                mode,
                args.ObfuscatedMessage != null,
                timeline.Duration,
                ++_sequence),
            Filter.Pvs(uid));
    }

    private bool TryGetSound(BarkData data, out SoundSpecifier sound)
    {
        if (data.Sound != null)
        {
            sound = data.Sound;
            return true;
        }

        if (_proto.TryIndex(data.Proto, out var proto) ||
            _proto.TryIndex(BarkData.DefaultProto, out proto))
        {
            sound = proto.Sound;
            return true;
        }

        sound = default!;
        return false;
    }
}
