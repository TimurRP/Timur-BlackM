using System.Numerics;
using Content.Shared._BlackM.BlackOps;
using Content.Shared.Camera;
using Content.Shared.CCVar;
using Content.Shared.Movement.Systems;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.BlackOps;

public sealed record TacticalDashCueLocalEvent(NetEntity Performer, bool Stopping, Vector2 Direction);

[RegisterComponent]
public sealed partial class PhaseViewImpulseComponent : Component
{
    public Vector2 Offset;
}

public sealed partial class PhaseFeedbackSystem : EntitySystem
{
    [Dependency] private SharedContentEyeSystem _eye = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IConfigurationManager _configuration = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private EntityUid? _subject;
    private Vector2 _direction;
    private float _elapsed;
    private float _duration;
    private float _amplitude;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<TacticalDashCueEvent>(OnDashCue);
        SubscribeLocalEvent<PhaseViewImpulseComponent, GetEyeOffsetEvent>(OnGetEyeOffset);
    }

    private void OnDashCue(TacticalDashCueEvent ev)
    {
        RaiseLocalEvent(new TacticalDashCueLocalEvent(ev.Performer, ev.Stopping, ev.Direction));
        var style = _prototypes.Index(TacticalMotionFeedbackSystem.Settings);
        BeginShake(ev.Performer, ev.Stopping ? ev.Direction : -ev.Direction,
            ev.Stopping ? style.StopShakeDuration : style.StartShakeDuration,
            ev.Stopping ? style.StopShakeStrength : style.StartShakeStrength);
    }

    public void OnDodgeAvoided(TacticalDodgeAvoidedEvent ev)
    {
        var style = _prototypes.Index(TacticalMotionFeedbackSystem.Settings);
        var lateral = new Vector2(-ev.Direction.Y, ev.Direction.X);
        BeginShake(ev.Performer, lateral, style.AvoidShakeDuration, style.AvoidShakeStrength);
    }

    private void BeginShake(NetEntity performer, Vector2 direction, float duration, float strength)
    {
        if (_player.LocalEntity is not { } uid || GetNetEntity(uid) != performer || duration <= 0f || strength <= 0f)
            return;

        if (_subject != uid)
            ClearImpulse();

        _subject = uid;
        _elapsed = 0f;
        _duration = duration;
        _amplitude = strength;
        _direction = direction == Vector2.Zero ? Vector2.UnitX : Vector2.Normalize(direction);
    }

    private void OnGetEyeOffset(Entity<PhaseViewImpulseComponent> ent, ref GetEyeOffsetEvent args)
    {
        if (_player.LocalEntity == ent.Owner)
            args.Offset += ent.Comp.Offset;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_subject is not { } uid)
            return;

        _elapsed += frameTime;
        if (_elapsed >= _duration || _player.LocalEntity != uid || TerminatingOrDeleted(uid))
        {
            ClearImpulse();
            return;
        }

        var style = _prototypes.Index(TacticalMotionFeedbackSystem.Settings);
        var scale = _configuration.GetCVar(CCVars.ScreenShakeIntensity);
        var envelope = 1f - _elapsed / _duration;
        var oscillation = MathF.Sin(_elapsed * MathF.Tau * style.ShakeFrequency);
        var impulse = EnsureComp<PhaseViewImpulseComponent>(uid);
        impulse.Offset = _direction * (oscillation * envelope * envelope * _amplitude * scale);
        RefreshEye(uid);
    }

    private void ClearImpulse()
    {
        if (_subject is not { } uid)
            return;

        _subject = null;
        if (TerminatingOrDeleted(uid))
            return;

        RemComp<PhaseViewImpulseComponent>(uid);
        RefreshEye(uid);
    }

    private void RefreshEye(EntityUid uid)
    {
        if (TryComp(uid, out EyeComponent? eye))
            _eye.UpdateEyeOffset((uid, eye));
    }

    public override void Shutdown()
    {
        ClearImpulse();
        base.Shutdown();
    }
}
