using Content.Shared._BlackM.Hunger;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Robust.Client.Graphics;
using Robust.Client.Player;

namespace Content.Client._BlackM.Hunger;

public sealed partial class StarvationSystem : SharedStarvationSystem
{
    private const float FadeResponse = 2.5f;
    private const float Epsilon = 0.001f;

    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    private HungerVignetteOverlay _overlay = default!;
    private EntityUid? _viewer;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new HungerVignetteOverlay();
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay(_overlay);
        base.Shutdown();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var viewer = _player.LocalEntity;
        if (viewer != _viewer)
        {
            _viewer = viewer;
            _overlay.Severity = 0f;
        }

        var target = 0f;
        if (viewer is { } uid &&
            TryComp<StarvationComponent>(uid, out var hunger) &&
            TryComp<SatiationComponent>(uid, out var satiation) &&
            _mobState.IsAlive(uid))
        {
            target = GetSeverity((uid, hunger, satiation));
            _overlay.Alpha = hunger.VignetteAlpha;
            _overlay.InnerRadius = hunger.VignetteInnerRadius;
            _overlay.OuterRadius = hunger.VignetteOuterRadius;
            _overlay.Color = hunger.VignetteColor;
        }

        var severity = _overlay.Severity;
        severity += (target - severity) * (1f - MathF.Exp(-FadeResponse * frameTime));
        if (MathF.Abs(target - severity) < Epsilon)
            severity = target;

        _overlay.Severity = severity;
    }
}
