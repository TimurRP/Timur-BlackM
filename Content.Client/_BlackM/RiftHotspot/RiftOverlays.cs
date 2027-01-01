using System.Numerics;
using Content.Shared._BlackM.RiftHotspot;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.RiftHotspot;

public sealed class RiftShaderPool
{
    private readonly ShaderPrototype _prototype;
    private readonly List<ShaderInstance> _instances = new();
    private int _used;

    public RiftShaderPool(IPrototypeManager prototypes, ProtoId<ShaderPrototype> id)
    {
        _prototype = prototypes.Index(id);
    }

    public void Reset()
    {
        _used = 0;
    }

    public ShaderInstance Next()
    {
        if (_used == _instances.Count)
            _instances.Add(_prototype.InstanceUnique());

        return _instances[_used++];
    }
}

public sealed partial class RiftFxOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private static readonly ProtoId<ShaderPrototype> PortalShader = "BlackMRiftHotspot";
    private static readonly ProtoId<ShaderPrototype> BurstShader = "BlackMRiftBurst";
    private static readonly Vector2 ShadowOffset = new(0f, -0.3f);
    private const float EdgeFraction = 0.78f;
    private const float ShadowRadius = 0.32f;
    private const float ShadowAlpha = 0.22f;
    private const float ActiveMargin = 10f;

    private readonly SharedTransformSystem _transform;
    private readonly RiftFxSystem _fx;
    private readonly RiftLeapSystem _leap;
    private readonly RiftShaderPool _portals;
    private readonly RiftShaderPool _bursts;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;
    public override bool RequestScreenTexture { get; set; }

    public RiftFxOverlay()
    {
        IoCManager.InjectDependencies(this);
        _transform = _entities.System<SharedTransformSystem>();
        _fx = _entities.System<RiftFxSystem>();
        _leap = _entities.System<RiftLeapSystem>();
        _portals = new RiftShaderPool(_proto, PortalShader);
        _bursts = new RiftShaderPool(_proto, BurstShader);
        ZIndex = 2;
    }

    public void UpdateActive(MapId map, Box2 view)
    {
        RequestScreenTexture = map != MapId.Nullspace && AnyVisible(map, view.Enlarged(ActiveMargin));
    }

    private bool AnyVisible(MapId map, Box2 view)
    {
        var hotspots = _entities.EntityQueryEnumerator<RiftHotspotComponent, TransformComponent>();
        while (hotspots.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapID == map && view.Contains(_transform.GetWorldPosition(xform)))
                return true;
        }

        var visuals = _entities.EntityQueryEnumerator<RiftPortalVisualComponent, TransformComponent>();
        while (visuals.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapID == map && view.Contains(_transform.GetWorldPosition(xform)))
                return true;
        }

        var flashes = _entities.EntityQueryEnumerator<RiftFlashComponent, TransformComponent>();
        while (flashes.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapID == map && view.Contains(_transform.GetWorldPosition(xform)))
                return true;
        }

        var leaps = _entities.EntityQueryEnumerator<RiftLeapComponent, TransformComponent>();
        while (leaps.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapID == map && view.Contains(_transform.GetWorldPosition(xform)))
                return true;
        }

        return false;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return RequestScreenTexture;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        _portals.Reset();
        _bursts.Reset();

        var handle = args.WorldHandle;
        var now = _timing.CurTime;
        var real = (float) (_timing.RealTime.TotalSeconds % 3600.0);
        var view = args.WorldAABB.Enlarged(2f);

        DrawPortals(handle, args, now, real);
        DrawFlashes(handle, args, now, real, view);
        DrawLeaps(handle, args, now, view);
        handle.UseShader(null);
    }

    private void DrawPortals(DrawingHandleWorld handle, in OverlayDrawArgs args, TimeSpan now, float real)
    {
        var hotspots = _entities.EntityQueryEnumerator<RiftHotspotComponent, TransformComponent>();
        while (hotspots.MoveNext(out var uid, out var hotspot, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            var presence = RiftHotspotMath.Presence(hotspot, now);
            DrawPortal(handle, args.WorldAABB, _transform.GetWorldPosition(xform), hotspot.VisualRadius, presence, hotspot.Color, real + uid.Id % 97 * 3.7f);
        }

        var visuals = _entities.EntityQueryEnumerator<RiftPortalVisualComponent, TransformComponent>();
        while (visuals.MoveNext(out var uid, out var visual, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            var presence = visual.Presence * _fx.Opening(visual, now);
            DrawPortal(handle, args.WorldAABB, _transform.GetWorldPosition(xform), visual.Radius, presence, visual.Color, real + uid.Id % 89 * 2.9f);
        }
    }

    private void DrawPortal(DrawingHandleWorld handle, Box2 view, Vector2 center, float radius, float presence, Color color, float time)
    {
        if (presence <= 0.001f)
            return;

        var half = radius / EdgeFraction;
        var box = Box2.CenteredAround(center, new Vector2(half * 2f));
        if (!view.Intersects(box))
            return;

        var shader = _portals.Next();
        shader.SetParameter("SCREEN_TEXTURE", ScreenTexture!);
        shader.SetParameter("fieldColor", color);
        shader.SetParameter("time", time);
        shader.SetParameter("presence", presence);
        shader.SetParameter("pulse", 0.8f + 0.2f * MathF.Sin(time * 3.1f));

        handle.UseShader(shader);
        handle.DrawTextureRect(Texture.White, box);
    }

    private void DrawFlashes(DrawingHandleWorld handle, in OverlayDrawArgs args, TimeSpan now, float real, Box2 view)
    {
        var flashes = _entities.EntityQueryEnumerator<RiftFlashComponent, TransformComponent>();
        while (flashes.MoveNext(out var uid, out var flash, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            var center = _transform.GetWorldPosition(xform);
            if (!view.Contains(center))
                continue;

            var time = real + uid.Id % 71 * 2.3f;
            if (flash.Kind == RiftFlashKind.Mote)
            {
                var drift = new Vector2(MathF.Sin(time * 0.37f), MathF.Sin(time * 0.53f + 1.3f)) * 0.25f;
                var fade = 0.55f + 0.45f * MathF.Sin(time * 0.9f);
                DrawBurst(handle, center + drift, flash.Radius, flash.Kind, 0.5f, flash.Color, time, fade);
                continue;
            }

            var progress = _fx.Progress(flash, now);
            if (progress >= 1f)
                continue;

            DrawBurst(handle, center, flash.Radius, flash.Kind, progress, flash.Color, time, 1f);
        }
    }

    private void DrawBurst(DrawingHandleWorld handle, Vector2 center, float radius, RiftFlashKind kind, float progress, Color color, float time, float intensity)
    {
        var shader = _bursts.Next();
        shader.SetParameter("SCREEN_TEXTURE", ScreenTexture!);
        shader.SetParameter("fieldColor", color);
        shader.SetParameter("time", time);
        shader.SetParameter("progress", progress);
        shader.SetParameter("mode", (float) kind);
        shader.SetParameter("intensity", intensity);
        handle.UseShader(shader);
        handle.DrawTextureRect(Texture.White, Box2.CenteredAround(center, new Vector2(radius * 2f)));
    }

    private void DrawLeaps(DrawingHandleWorld handle, in OverlayDrawArgs args, TimeSpan now, Box2 view)
    {
        handle.UseShader(null);
        var leaps = _entities.EntityQueryEnumerator<RiftLeapComponent, TransformComponent>();
        while (leaps.MoveNext(out _, out var leap, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            var ground = _transform.GetWorldPosition(xform);
            if (!view.Contains(ground))
                continue;

            var arc = MathF.Sin(_leap.Progress(leap, now) * MathF.PI);
            var radius = ShadowRadius * (1f - 0.45f * arc);
            var alpha = ShadowAlpha * (1f - 0.6f * arc);
            handle.DrawCircle(ground + ShadowOffset, radius, Color.Black.WithAlpha(alpha));
            handle.DrawCircle(ground + ShadowOffset, radius * 0.6f, Color.Black.WithAlpha(alpha));
        }
    }
}

public abstract partial class RiftFogOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private static readonly ProtoId<ShaderPrototype> FogShader = "BlackMRiftFog";

    public enum FogTint : byte
    {
        Deep,
        Far,
        Near,
        Mist,
    }

    public readonly record struct FogLayer(
        float Depth,
        float Size,
        float Period,
        Vector2 Drift,
        FogTint Tint,
        FogTint Glow,
        float Alpha,
        float Density,
        float Softness,
        float Shine,
        bool Mist);

    private readonly SharedMapSystem _maps;
    private readonly FogLayer[] _layers;
    private readonly ShaderInstance[] _shaders;
    private readonly OverlaySpace _space;

    public override OverlaySpace Space => _space;

    protected RiftFogOverlay(OverlaySpace space, int zIndex, FogLayer[] layers)
    {
        IoCManager.InjectDependencies(this);
        _maps = _entities.System<SharedMapSystem>();
        _space = space;
        _layers = layers;
        _shaders = new ShaderInstance[layers.Length];
        for (var i = 0; i < layers.Length; i++)
            _shaders[i] = _proto.Index(FogShader).InstanceUnique();

        ZIndex = zIndex;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        var map = _maps.GetMapOrInvalid(args.MapId);
        return _entities.HasComponent<RiftAtmosphereComponent>(map);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var map = _maps.GetMapOrInvalid(args.MapId);
        if (!_entities.TryGetComponent<RiftAtmosphereComponent>(map, out var atmosphere))
            return;

        var handle = args.WorldHandle;
        var view = args.WorldAABB.Enlarged(1f);
        var center = view.Center;
        var time = (float) (_timing.RealTime.TotalSeconds % 7200.0);

        for (var i = 0; i < _layers.Length; i++)
        {
            var layer = _layers[i];
            var strength = layer.Mist ? atmosphere.MistDensity : atmosphere.Density;
            if (strength <= 0f)
                continue;

            var shader = _shaders[i];
            var tint = Tint(atmosphere, layer.Tint);
            shader.SetParameter("fogColor", tint.WithAlpha(layer.Alpha));
            shader.SetParameter("glowColor", Tint(atmosphere, layer.Glow));
            shader.SetParameter("drift", layer.Drift);
            shader.SetParameter("time", time);
            shader.SetParameter("period", layer.Period);
            shader.SetParameter("density", layer.Density * strength);
            shader.SetParameter("softness", layer.Softness);
            shader.SetParameter("glow", layer.Shine);
            shader.SetParameter("seed", (float) (atmosphere.Seed % 997 + i * 37));
            handle.UseShader(shader);

            var offset = center * (1f - layer.Depth);
            var local = view.Translated(-offset);
            var minX = (int) MathF.Floor(local.Left / layer.Size);
            var maxX = (int) MathF.Floor(local.Right / layer.Size);
            var minY = (int) MathF.Floor(local.Bottom / layer.Size);
            var maxY = (int) MathF.Floor(local.Top / layer.Size);

            for (var x = minX; x <= maxX; x++)
            {
                for (var y = minY; y <= maxY; y++)
                {
                    var origin = new Vector2(x * layer.Size, y * layer.Size) + offset;
                    handle.DrawTextureRect(Texture.White, new Box2(origin, origin + new Vector2(layer.Size)));
                }
            }
        }

        handle.UseShader(null);
    }

    private static Color Tint(RiftAtmosphereComponent atmosphere, FogTint tint)
    {
        return tint switch
        {
            FogTint.Deep => atmosphere.DeepColor,
            FogTint.Far => atmosphere.FarColor,
            FogTint.Near => atmosphere.NearColor,
            _ => atmosphere.MistColor,
        };
    }
}

public sealed partial class RiftVoidFogOverlay : RiftFogOverlay
{
    public RiftVoidFogOverlay(int zIndex, FogLayer[] layers) : base(OverlaySpace.WorldSpaceBelowWorld, zIndex, layers)
    {
    }
}

public sealed partial class RiftGroundMistOverlay : RiftFogOverlay
{
    public RiftGroundMistOverlay(FogLayer[] layers) : base(OverlaySpace.WorldSpaceBelowFOV, 1, layers)
    {
    }
}
