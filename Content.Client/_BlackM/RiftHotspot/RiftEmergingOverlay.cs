using System.Numerics;
using Content.Shared._BlackM.RiftHotspot;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.RiftHotspot;

public sealed partial class RiftEmergingOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const int TrailPoints = 20;
    private const float TrailLength = 0.32f;

    private readonly SharedTransformSystem _transform;
    private readonly Vector2[] _trail = new Vector2[TrailPoints];
    private readonly Vector2[] _quad = new Vector2[4];

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public RiftEmergingOverlay()
    {
        IoCManager.InjectDependencies(this);
        _transform = _entities.System<SharedTransformSystem>();
        ZIndex = 1;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var now = _timing.CurTime;
        var eyeRotation = args.Viewport.Eye?.Rotation ?? Angle.Zero;

        var query = _entities.EntityQueryEnumerator<RiftEmergingComponent, TransformComponent>();
        while (query.MoveNext(out var emerging, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            var landing = _transform.GetWorldPosition(xform);
            if (!args.WorldAABB.Enlarged(3f).Contains(landing) && !args.WorldAABB.Enlarged(3f).Contains(emerging.Origin))
                continue;

            var progress = RiftEmergingMath.Flight(emerging, now);
            var color = emerging.Color;
            var bright = Color.InterpolateBetween(color, Color.White, 0.55f);

            if (progress < 0.4f)
            {
                var k = 1f - progress / 0.4f;
                var r = 0.35f + 1.3f * (1f - k);
                handle.DrawCircle(emerging.Origin, r, color.WithAlpha(0.18f * k));
                handle.DrawCircle(emerging.Origin, r * 0.55f, bright.WithAlpha(0.3f * k));
                Ring(handle, emerging.Origin, r, bright.WithAlpha(0.7f * k));
            }

            if (progress < 1f)
            {
                var start = Math.Max(0f, progress - TrailLength);
                for (var i = 0; i < TrailPoints; i++)
                {
                    var t = start + (progress - start) * i / (TrailPoints - 1);
                    _trail[i] = RiftEmergingMath.Position(emerging, landing, t, eyeRotation);
                }

                var fade = 1f - RiftEmergingMath.Smooth((progress - 0.75f) / 0.25f);
                DrawTrail(handle, 0.34f, color.WithAlpha(0.22f * fade));
                DrawTrail(handle, 0.17f, color.WithAlpha(0.45f * fade));
                DrawTrail(handle, 0.06f, bright.WithAlpha(0.8f * fade));

                var head = _trail[TrailPoints - 1];
                var glow = 1f - progress * 0.5f;
                handle.DrawCircle(head, 0.75f, color.WithAlpha(0.1f * glow));
                handle.DrawCircle(head, 0.5f, color.WithAlpha(0.16f * glow));
                handle.DrawCircle(head, 0.3f, bright.WithAlpha(0.22f * glow));
            }
            else
            {
                var land = RiftEmergingMath.Landing(emerging, now);
                var k = 1f - land;
                var r = 0.3f + 1.4f * RiftEmergingMath.Smooth(land);
                handle.DrawCircle(landing, r, color.WithAlpha(0.2f * k));
                Ring(handle, landing, r, bright.WithAlpha(0.85f * k));
                Ring(handle, landing, r * 0.7f, color.WithAlpha(0.5f * k));
            }
        }
    }

    private void DrawTrail(DrawingHandleWorld handle, float width, Color color)
    {
        for (var i = 0; i < TrailPoints - 1; i++)
        {
            var a = _trail[i];
            var b = _trail[i + 1];
            var dir = b - a;
            if (dir.LengthSquared() < 0.000001f)
                continue;

            var normal = new Vector2(-dir.Y, dir.X) / dir.Length();
            var fa = (float) i / (TrailPoints - 1);
            var fb = (float) (i + 1) / (TrailPoints - 1);
            var wa = width * fa * 0.5f;
            var wb = width * fb * 0.5f;

            _quad[0] = a + normal * wa;
            _quad[1] = b + normal * wb;
            _quad[2] = b - normal * wb;
            _quad[3] = a - normal * wa;
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _quad, color.WithAlpha(color.A * fb));
        }
    }

    private static void Ring(DrawingHandleWorld handle, Vector2 center, float radius, Color color)
    {
        handle.DrawCircle(center, radius, color, false);
        handle.DrawCircle(center, radius + 0.03f, color.WithAlpha(color.A * 0.6f), false);
        handle.DrawCircle(center, radius - 0.03f, color.WithAlpha(color.A * 0.6f), false);
    }
}
