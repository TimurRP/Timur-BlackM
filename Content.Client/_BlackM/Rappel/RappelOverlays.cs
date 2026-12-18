using System.Numerics;
using Content.Shared._BlackM.Rappel;
using Robust.Client.Graphics;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Rappel;

public sealed partial class RappelRopeOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IResourceCache _resources = default!;

    private readonly SharedTransformSystem _xform;
    private readonly SpriteSystem _sprites;
    private readonly RappelSystem _rappel;
    private readonly Texture _rope;
    private readonly List<Vector2> _drawnPositions = new();

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public RappelRopeOverlay()
    {
        IoCManager.InjectDependencies(this);
        _xform = _entMan.System<SharedTransformSystem>();
        _sprites = _entMan.System<SpriteSystem>();
        _rappel = _entMan.System<RappelSystem>();
        _rope = _resources.GetResource<TextureResource>("/Textures/_BlackM/Effects/Rappel/rope_segment.png").Texture;
        ZIndex = (int) Content.Shared.DrawDepth.DrawDepth.Objects;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is not { } eye)
            return;

        var handle = args.WorldHandle;
        var now = _timing.CurTime;
        var view = new RappelView(eye.Rotation, args.Viewport.LocalToWorld(Vector2.Zero).Position);
        _drawnPositions.Clear();
        var ropes = _entMan.EntityQueryEnumerator<RappelDeployedRopeComponent, TransformComponent>();
        while (ropes.MoveNext(out _, out var rope, out var ropeXform))
        {
            if (ropeXform.MapID != args.MapId ||
                rope.LifeStage > ComponentLifeStage.Running || rope.Landed || !rope.InUse)
                continue;
            var position = _xform.GetWorldPosition(ropeXform);
            if (_drawnPositions.Exists(p => Vector2.DistanceSquared(p, position) <= 0.0025f))
                continue;
            _drawnPositions.Add(position);
            var (top, tip) = view.GetRopeSpan(position, rope, now);
            if (args.WorldAABB.Intersects(Box2.FromTwoPoints(top, tip).Enlarged(1f)))
                DrawRope(handle, tip, Vector2.Distance(top, tip), view.Rotation);
        }

        var actors = _entMan.EntityQueryEnumerator<RappellingComponent, TransformComponent>();
        while (actors.MoveNext(out var uid, out var rappel, out var xform))
        {
            if (xform.MapID != args.MapId || !RappelSystem.IsAnimating(rappel, now) ||
                !_rappel.TryGetBody(uid, out var sprite))
                continue;
            if (uid == _player.LocalEntity && _entMan.TryGetComponent<EyeComponent>(uid, out var playerEye) &&
                playerEye.Eye == eye)
                continue;

            var body = view.GetBodyPosition(_xform.GetWorldPosition(xform), rappel, now);
            if (args.WorldAABB.Enlarged(1.5f).Contains(body))
                _sprites.RenderSprite((uid, sprite), handle, eye.Rotation, _xform.GetWorldRotation(uid), body,
                    _sprites.GetPostShaders((uid, sprite)));
        }
    }

    private void DrawRope(DrawingHandleWorld handle, Vector2 tip, float length, Angle rotation)
    {
        const float halfWidth = 2.5f / 32f;
        var count = Math.Clamp((int) MathF.Ceiling(length * 4f), 1, 160);
        var step = length / count;
        handle.SetTransform(Matrix3Helpers.CreateTransform(tip, rotation));
        for (var i = 0; i < count; i++)
        {
            var bottom = i * step;
            handle.DrawTextureRect(_rope, new Box2(-halfWidth, bottom, halfWidth, bottom + step));
        }
        handle.SetTransform(Matrix3x2.Identity);
    }
}

public sealed partial class RappelConsoleOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly RappelSystem _rappel;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public RappelConsoleOverlay()
    {
        IoCManager.InjectDependencies(this);
        _rappel = _entMan.System<RappelSystem>();
        ZIndex = 6;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_rappel.ConsoleState is not { ZoneFound: true } state || _rappel.ConsoleCamera is not { } camera)
            return;

        if (!_entMan.TryGetComponent<TransformComponent>(camera, out var camXform) || camXform.MapID != args.MapId)
            return;

        if (_rappel.ConsoleEye == null || args.Viewport.Eye != _rappel.ConsoleEye)
            return;

        var handle = args.WorldHandle;
        handle.DrawCircle(state.ZoneCenter, state.ZoneRadius, Color.White.WithAlpha(0.2f), false);
        if (state.Target is { } target)
            DrawCrosshair(handle, target, 0.18f, Color.White.WithAlpha(0.65f));
        foreach (var slot in state.AvailableSlots)
            handle.DrawCircle(slot, 0.22f, Color.FromHex("#b4e5c4"), false);
        foreach (var slot in state.ReservedSlots)
            handle.DrawCircle(slot, 0.22f, Color.FromHex("#f0c674"), false);
        foreach (var slot in state.BlockedSlots)
            DrawCrosshair(handle, slot, 0.18f, Color.FromHex("#d87575"));

        if (_rappel.ConsoleHover is { } hover &&
            Vector2.Distance(hover, state.ZoneCenter) <= state.ZoneRadius)
        {
            DrawCrosshair(handle, hover, 0.25f, Color.White.WithAlpha(0.65f));
        }
    }

    private static void DrawCrosshair(DrawingHandleWorld handle, Vector2 pos, float size, Color color)
    {
        handle.DrawCircle(pos, size, color, false);
        handle.DrawLine(pos - new Vector2(size * 1.4f, 0), pos - new Vector2(size * 0.4f, 0), color);
        handle.DrawLine(pos + new Vector2(size * 0.4f, 0), pos + new Vector2(size * 1.4f, 0), color);
        handle.DrawLine(pos - new Vector2(0, size * 1.4f), pos - new Vector2(0, size * 0.4f), color);
        handle.DrawLine(pos + new Vector2(0, size * 0.4f), pos + new Vector2(0, size * 1.4f), color);
    }
}
