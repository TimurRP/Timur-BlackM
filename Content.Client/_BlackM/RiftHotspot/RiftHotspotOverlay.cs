using System.Numerics;
using Content.Shared._BlackM.RiftHotspot;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.RiftHotspot;

public sealed partial class RiftHotspotOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private static readonly ProtoId<ShaderPrototype> Shader = "BlackMRiftHotspot";
    private const float EdgeFraction = 0.78f;

    private readonly SharedTransformSystem _transform;
    private readonly ShaderInstance _shader;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;
    public override bool RequestScreenTexture { get; set; } = true;

    public RiftHotspotOverlay()
    {
        IoCManager.InjectDependencies(this);
        _transform = _entities.System<SharedTransformSystem>();
        _shader = _proto.Index(Shader).InstanceUnique();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        var handle = args.WorldHandle;
        var now = _timing.CurTime;
        var real = (float) (_timing.RealTime.TotalSeconds % 3600.0);

        var query = _entities.EntityQueryEnumerator<RiftHotspotComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var hotspot, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            var center = _transform.GetWorldPosition(xform);
            var half = hotspot.Radius / EdgeFraction;
            var box = Box2.CenteredAround(center, new Vector2(half * 2f));
            if (!args.WorldAABB.Intersects(box))
                continue;

            var presence = Presence(hotspot, now);
            if (presence <= 0.001f)
                continue;

            var time = real + uid.Id % 97 * 3.7f;
            var pulse = 0.8f + 0.2f * MathF.Sin(time * 3.1f);

            _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
            _shader.SetParameter("fieldColor", hotspot.Color);
            _shader.SetParameter("time", time);
            _shader.SetParameter("presence", presence);
            _shader.SetParameter("pulse", pulse);

            handle.UseShader(_shader);
            handle.DrawTextureRect(Texture.White, box);
        }

        handle.UseShader(null);
    }

    private static float Presence(RiftHotspotComponent hotspot, TimeSpan now)
    {
        var open = hotspot.OpenDuration <= TimeSpan.Zero
            ? 1f
            : Math.Clamp((float) ((now - hotspot.OpenStart) / hotspot.OpenDuration), 0f, 1f);
        var value = Smooth(open);

        if (hotspot.CollapseStart is { } collapse)
        {
            var progress = hotspot.CollapseDuration <= TimeSpan.Zero
                ? 1f
                : Math.Clamp((float) ((now - collapse) / hotspot.CollapseDuration), 0f, 1f);
            var flare = progress < 0.2f ? 1f + progress * 0.75f : 1.15f * (1f - Smooth((progress - 0.2f) / 0.8f));
            value *= flare;
        }

        return value;
    }

    private static float Smooth(float x)
    {
        x = Math.Clamp(x, 0f, 1f);
        return x * x * (3f - 2f * x);
    }
}
