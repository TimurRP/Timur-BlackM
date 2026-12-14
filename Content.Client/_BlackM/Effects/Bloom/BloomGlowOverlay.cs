using System.Numerics;
using Content.Shared._BlackM.Effects.Bloom;
using Content.Shared.Light;
using Content.Shared.Light.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Physics;
using Robust.Shared.Enums;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.Effects.Bloom;

public sealed class BloomGlowOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> GlowShader = "BlackMLightGlow";
    private static readonly Enum TubeLayer = PoweredLightLayers.Glow;
    private static readonly Enum EmergencyLayer = EmergencyLightVisualLayers.LightOn;
    private const float TubeHalfPixels = 8f;
    private const float TubeReachPixels = 15f;

    private readonly BloomLightLookupSystem _lightLookup;
    private readonly ILightManager _lightManager;
    private readonly EntityQuery<PointLightComponent> _pointLightQuery;
    private readonly EntityQuery<SpriteComponent> _spriteQuery;
    private readonly SpriteSystem _sprite;
    private readonly TransformSystem _transform;
    private readonly ShaderInstance _tubeShader;
    private readonly ShaderInstance _bulbShader;
    private readonly List<GlowEntry> _tubes = [];
    private readonly List<GlowEntry> _bulbs = [];

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;
    public float GlowStrength;

    public BloomGlowOverlay(
        BloomLightLookupSystem lightLookup,
        ILightManager lightManager,
        IPrototypeManager prototypeManager,
        SpriteSystem spriteSystem,
        TransformSystem transform,
        EntityQuery<PointLightComponent> pointLightQuery,
        EntityQuery<SpriteComponent> spriteQuery,
        int zIndex,
        float strength)
    {
        _lightLookup = lightLookup;
        _lightManager = lightManager;
        _sprite = spriteSystem;
        _transform = transform;
        _pointLightQuery = pointLightQuery;
        _spriteQuery = spriteQuery;
        var shader = prototypeManager.Index(GlowShader);
        _tubeShader = shader.InstanceUnique();
        _tubeShader.SetParameter("half_length", TubeHalfPixels / TubeReachPixels);
        _bulbShader = shader.InstanceUnique();
        _bulbShader.SetParameter("half_length", 0f);
        GlowStrength = strength;
        ZIndex = zIndex;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (!_lightManager.Enabled || GlowStrength <= 0f || args.Viewport.Eye is not { } eye)
            return false;

        _tubes.Clear();
        _bulbs.Clear();
        var state = new GlowQuery(this, eye.Rotation);
        _lightLookup.QueryAabb(ref state, Collect, args.MapId, args.WorldAABB);
        return _tubes.Count != 0 || _bulbs.Count != 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var previousShader = handle.GetShader();
        var previousTransform = handle.GetTransform();
        try
        {
            DrawGroup(handle, _tubeShader, _tubes);
            DrawGroup(handle, _bulbShader, _bulbs);
        }
        finally
        {
            handle.SetTransform(previousTransform);
            handle.UseShader(previousShader);
        }
    }

    private static void DrawGroup(DrawingHandleWorld handle, ShaderInstance shader, List<GlowEntry> lights)
    {
        if (lights.Count == 0)
            return;

        handle.UseShader(shader);
        foreach (var light in lights)
        {
            handle.SetTransform(light.Transform);
            handle.DrawRect(light.Bounds, light.Tint);
        }
    }

    protected override void DisposeBehavior()
    {
        _tubeShader.Dispose();
        _bulbShader.Dispose();
        base.DisposeBehavior();
    }

    private static bool Collect(ref GlowQuery query, in ComponentTreeEntry<BloomLightMarkerComponent> entry)
    {
        query.Overlay.CollectFixture(entry, query.EyeRotation);
        return true;
    }

    private void CollectFixture(in ComponentTreeEntry<BloomLightMarkerComponent> entry, Angle eyeRotation)
    {
        if (!_pointLightQuery.TryComp(entry.Uid, out var light) ||
            !light.Enabled || light.ContainerOccluded || light.Energy <= 0f || light.Radius <= 0f ||
            !_spriteQuery.TryComp(entry.Uid, out var sprite) ||
            !sprite.Visible || sprite.ContainerOccluded)
            return;

        var fixture = entry.Component;
        var shape = fixture.Shape;
        var key = shape == FixtureBloomShape.Emergency ? EmergencyLayer : TubeLayer;
        if (!_sprite.TryGetLayer((entry.Uid, sprite), key, out var layer, false) ||
            !layer.Visible || layer.Blank)
            return;

        var tint = light.Color * fixture.GlowTint;
        var opacity = tint.A * sprite.Color.A * layer.Color.A * Intensity(GlowStrength, light.Energy);
        if (opacity <= 0f)
            return;

        var (_, rotation, matrix) = _transform.GetWorldPositionRotationMatrix(entry.Transform);
        var direction = shape == FixtureBloomShape.Floor
            ? RsiDirection.South
            : SpriteComponent.Layer.GetDirection(RsiDirectionType.Dir4, (rotation + eyeRotation).Reduced().FlipPositive());
        layer.GetLayerDrawMatrix(direction, out var layerMatrix);
        var emitter = Vector2.Transform(EmitterPixels(shape, direction) / EyeManager.PixelsPerMeter, layerMatrix);
        var tube = shape == FixtureBloomShape.Tube;
        var bounds = Box2.CenteredAround(emitter + fixture.GlowOffset, 2f * Extents(shape));
        (tube ? _tubes : _bulbs).Add(new GlowEntry(sprite.LocalMatrix * matrix, bounds, tint.WithAlpha(opacity)));
    }

    internal static Vector2 Extents(FixtureBloomShape shape)
    {
        var pixels = shape switch
        {
            FixtureBloomShape.Tube => new Vector2(TubeReachPixels + TubeHalfPixels, TubeReachPixels),
            FixtureBloomShape.Floor => new Vector2(18f),
            FixtureBloomShape.Emergency => new Vector2(11f),
            _ => new Vector2(12f),
        };
        return pixels / EyeManager.PixelsPerMeter;
    }

    internal static float Intensity(float strength, float energy)
    {
        if (energy <= 0f || !float.IsFinite(energy))
            return 0f;

        return 0.39f * Math.Clamp(strength, 0f, 1f) * energy / (0.52f + energy);
    }

    internal static Vector2 EmitterPixels(FixtureBloomShape shape, RsiDirection direction)
    {
        return (shape, direction) switch
        {
            (FixtureBloomShape.Tube, RsiDirection.South) => new(-0.5f, -6.5f),
            (FixtureBloomShape.Tube, RsiDirection.North) => new(-0.5f, 13.5f),
            (FixtureBloomShape.Tube, RsiDirection.East) => new(9.5f, -0.5f),
            (FixtureBloomShape.Tube, RsiDirection.West) => new(-9.5f, -0.5f),
            (FixtureBloomShape.Bulb, RsiDirection.South) => new(0f, -9f),
            (FixtureBloomShape.Bulb, RsiDirection.North) => new(0f, 16f),
            (FixtureBloomShape.Bulb, RsiDirection.East) => new(12f, 0f),
            (FixtureBloomShape.Bulb, RsiDirection.West) => new(-12f, 0f),
            (FixtureBloomShape.Emergency, RsiDirection.South) => new(-0.5f, -14.5f),
            (FixtureBloomShape.Emergency, RsiDirection.North) => new(-0.5f, 14.5f),
            (FixtureBloomShape.Emergency, RsiDirection.East) => new(14.5f, -0.5f),
            (FixtureBloomShape.Emergency, RsiDirection.West) => new(-14.5f, -0.5f),
            _ => Vector2.Zero,
        };
    }

    private readonly record struct GlowQuery(BloomGlowOverlay Overlay, Angle EyeRotation);
    private readonly record struct GlowEntry(Matrix3x2 Transform, Box2 Bounds, Color Tint);
}
