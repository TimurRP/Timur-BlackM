using Content.Shared._BlackM.Hunger;
using Content.Shared.Ghost.Components;
using Content.Shared.Mobs.Systems;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;

namespace Content.Client._BlackM.Hunger;

public sealed partial class HungerDarknessSystem : EntitySystem
{
    private const float FadeResponse = 6f;
    private const float OpacityEpsilon = 0.001f;

    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private MobStateSystem _mobs = default!;

    private HungerDarknessOverlay _overlay = default!;
    private EntityUid? _viewer;
    private float _opacity;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new HungerDarknessOverlay(this) { ZIndex = -100 };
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

        if (_players.LocalEntity is not { } viewer || HasComp<GhostComponent>(viewer) ||
            !_mobs.IsAlive(viewer) || !TryComp<BlackMHungerComponent>(viewer, out var hunger))
        {
            _viewer = null;
            _opacity = 0f;
            return;
        }

        if (_viewer != viewer)
        {
            _viewer = viewer;
            _opacity = 0f;
        }

        var target = hunger.DarknessLevel switch
        {
            0 => 0f,
            1 => 0.06f,
            2 => 0.12f,
            _ => 0.20f,
        };
        _opacity += (target - _opacity) * (1f - MathF.Exp(-FadeResponse * frameTime));
        if (MathF.Abs(_opacity - target) < OpacityEpsilon)
            _opacity = target;
    }

    private bool CanDraw(in OverlayDrawArgs args)
    {
        return _opacity > OpacityEpsilon && _viewer is { } viewer && _players.LocalEntity == viewer &&
               TryComp(viewer, out EyeComponent? eye) && ReferenceEquals(args.Viewport.Eye, eye.Eye);
    }

    private sealed class HungerDarknessOverlay(HungerDarknessSystem system) : Overlay
    {
        public override OverlaySpace Space => OverlaySpace.WorldSpace;

        protected override void Draw(in OverlayDrawArgs args)
        {
            if (system.CanDraw(args))
                args.WorldHandle.DrawRect(args.WorldBounds, Color.Black.WithAlpha(system._opacity));
        }
    }
}
