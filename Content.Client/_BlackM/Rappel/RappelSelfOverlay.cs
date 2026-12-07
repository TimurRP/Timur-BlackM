using System.Numerics;
using Content.Shared._BlackM.Rappel;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Graphics;
using Direction = Robust.Shared.Maths.Direction;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Rappel;

public sealed partial class RappelSelfOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IClyde _clyde = default!;

    private readonly SharedTransformSystem _transform;
    private readonly IRenderTexture _bodyTarget;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public RappelSelfOverlay()
    {
        IoCManager.InjectDependencies(this);
        _transform = _entities.System<SharedTransformSystem>();
        _bodyTarget = _clyde.CreateRenderTarget((128, 128),
            new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb, true),
            new TextureSampleParameters { Filter = false }, nameof(RappelSelfOverlay));
        ZIndex = 10;
    }

    protected override void DisposeBehavior()
    {
        _bodyTarget.Dispose();
        base.DisposeBehavior();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.ViewportControl is not { } viewport ||
            _player.LocalEntity is not { } uid ||
            !_entities.TryGetComponent<RappellingComponent>(uid, out var rappel) ||
            rappel.LifeStage > ComponentLifeStage.Running ||
            !_entities.TryGetComponent<TransformComponent>(uid, out var xform) ||
            xform.MapID != args.MapId ||
            !_entities.TryGetComponent<EyeComponent>(uid, out var eye) ||
            eye.Eye is not { } playerEye || args.Viewport.Eye != playerEye ||
            !_entities.System<RappelSystem>().TryGetBody(uid, out var sprite))
            return;

        var now = _timing.CurTime;
        if (!RappelSystem.IsAnimating(rappel, now))
            return;
        var view = new RappelView(playerEye.Rotation, args.Viewport.LocalToWorld(Vector2.Zero).Position);
        var body = view.GetBodyPosition(_transform.GetWorldPosition(xform), rappel, now);
        var screen = args.ScreenHandle;
        var center = viewport.WorldToScreen(body);
        var pixelsPerMeter = Vector2.Distance(center, viewport.WorldToScreen(body + view.Up));
        if (pixelsPerMeter <= 0f)
            return;

        screen.RenderInRenderTarget(_bodyTarget, () =>
        {
            screen.DrawEntity(uid, new Vector2(64f), Vector2.One,
                Angle.Zero, Angle.Zero, Direction.South, sprite);
        }, Color.Transparent);

        screen.SetTransform(Matrix3x2.Identity);
        var scale = pixelsPerMeter / 32f;
        var size = new Vector2(128f * scale);
        screen.DrawTextureRect(_bodyTarget.Texture, UIBox2.FromDimensions(center - size / 2f, size));
    }
}
