using System.Numerics;
using Content.Shared._BlackM.Vehicles.Helicopter;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Vehicles.Helicopter;

public sealed partial class BMParachuteOverlay : Overlay
{
    private const string CanopyPath = "/Textures/_BlackM/Effects/parachute.rsi";
    private const float PixelsPerMeter = 32f;
    private const float HarnessPixels = 2f;
    private const float ShoulderOffset = 0.2f;
    private const float RigLength = 1.35f;

    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IResourceCache _resources = default!;

    private readonly BMParachuteSystem _system;
    private readonly SharedTransformSystem _xform;
    private readonly SpriteSystem _sprites;
    private readonly Texture? _canopy;

    private static readonly Color ShadowColor = Color.FromHex("#0b0d08");
    private static readonly Color FallbackColor = Color.FromHex("#566234");

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public BMParachuteOverlay(BMParachuteSystem system)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        _xform = _entMan.System<SharedTransformSystem>();
        _sprites = _entMan.System<SpriteSystem>();

        if (_resources.TryGetResource<RSIResource>(CanopyPath, out var res) &&
            res.RSI.TryGetState("canopy", out var canopy))
        {
            _canopy = canopy.Frame0;
        }

        ZIndex = (int) Content.Shared.DrawDepth.DrawDepth.Overdoors;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is not { } eye)
            return;

        var handle = args.WorldHandle;
        var now = _timing.CurTime;
        var view = -eye.Rotation;
        var up = view.RotateVec(Vector2.UnitY);
        var side = view.RotateVec(Vector2.UnitX);
        var bounds = args.WorldAABB.Enlarged(12f);

        var query = _entMan.EntityQueryEnumerator<BMParachutingComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var chute, out var xform))
        {
            if (xform.MapID != args.MapId || !BMParachuteSystem.IsDescending(chute, now))
                continue;

            if (!_system.TryGetBody(uid, out var sprite))
                continue;

            var ground = _xform.GetWorldPosition(xform);
            if (!bounds.Contains(ground))
                continue;

            var progress = SharedBMHelicopterSystem.GetParachuteProgress(chute, now);
            var height = SharedBMHelicopterSystem.GetParachuteHeight(chute, now);
            var open = SharedBMHelicopterSystem.GetCanopyOpen(chute, now);
            var flare = SharedBMHelicopterSystem.Ease((progress - 0.9f) / 0.1f);
            var t = (float) now.TotalSeconds + uid.Id * 0.37f;

            var drift = 0f;
            if (_entMan.TryGetComponent<PhysicsComponent>(uid, out var physics))
                drift = Vector2.Dot(physics.LinearVelocity, side);

            var swing = (MathF.Sin(t * 1.35f) * 0.1f + MathF.Sin(t * 3.1f + 1.3f) * 0.025f) * open * (1f - flare * 0.7f)
                        - Math.Clamp(drift * 0.06f, -0.18f, 0.18f) * open;

            var rigAngle = view + new Angle(swing);
            var rigUp = rigAngle.RotateVec(Vector2.UnitY);
            var pivot = ground + up * (height + RigLength);
            var body = pivot - rigUp * RigLength;
            var harness = body + rigUp * ShoulderOffset;

            DrawShadow(handle, view, ground, height, chute.Height, open);

            handle.SetTransform(Matrix3x2.Identity);
            _sprites.RenderSprite((uid, sprite), handle, eye.Rotation, _xform.GetWorldRotation(xform), body,
                _sprites.GetPostShaders((uid, sprite)));

            if (open <= 0.02f)
                continue;

            var breathe = MathF.Sin(t * 2.2f) * 0.03f * open;
            var scaleX = (0.2f + 0.8f * open) * (1f + breathe) * (1f + flare * 0.08f);
            var scaleY = (1.3f - 0.3f * open) * (1f - breathe * 0.6f) * (1f - flare * 0.35f);
            var alpha = Math.Clamp(open * 3f, 0f, 1f);

            handle.SetTransform(Matrix3Helpers.CreateTransform(harness, rigAngle));
            if (_canopy != null)
            {
                var width = _canopy.Width / PixelsPerMeter * scaleX;
                var bottom = HarnessPixels / PixelsPerMeter * scaleY;
                var top = _canopy.Height / PixelsPerMeter * scaleY - bottom;
                handle.DrawTextureRect(_canopy, new Box2(-width / 2f, -bottom, width / 2f, top), Color.White.WithAlpha(alpha));
            }
            else
            {
                handle.DrawCircle(new Vector2(0f, 1.5f * scaleY), 0.9f * scaleX, FallbackColor.WithAlpha(alpha));
            }

            handle.SetTransform(Matrix3x2.Identity);
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    private static void DrawShadow(DrawingHandleWorld handle, Angle view, Vector2 ground, float height, float maxHeight, float open)
    {
        var h = maxHeight > 0f ? Math.Clamp(height / maxHeight, 0f, 1f) : 0f;

        DrawEllipse(handle, view, ground, 0.22f, 0.11f, ShadowColor.WithAlpha(0.5f - 0.3f * h));

        if (open <= 0.02f)
            return;

        var radius = (0.55f + 0.5f * h) * (0.2f + 0.8f * open);
        var alpha = (0.32f - 0.22f * h) * open;
        for (var i = 0; i < 3; i++)
        {
            var k = 1f - i * 0.18f;
            DrawEllipse(handle, view, ground, radius * k, radius * k * 0.6f, ShadowColor.WithAlpha(alpha * 0.45f));
        }
    }

    private static void DrawEllipse(DrawingHandleWorld handle, Angle view, Vector2 center, float rx, float ry, Color color)
    {
        handle.SetTransform(Matrix3x2.CreateScale(1f, ry / rx) * Matrix3Helpers.CreateTransform(center, view));
        handle.DrawCircle(Vector2.Zero, rx, color);
        handle.SetTransform(Matrix3x2.Identity);
    }
}
