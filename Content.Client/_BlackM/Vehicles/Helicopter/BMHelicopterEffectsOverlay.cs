using System.Numerics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Vehicles.Helicopter;

public struct BMHelicopterFx
{
    public EntityUid Uid;
    public MapId Map;
    public Vector2 Rotor;
    public Vector2 RotorGround;
    public Angle Rotation;
    public float Radius;
    public float ShadowRadius;
    public float BladeAngle;
    public float ShadowAngle;
    public float Spin;
    public float Blur;
    public float Alpha;
    public float Lift;
    public float Highness;
}

public sealed partial class BMHelicopterGroundOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> RotorShader = "BlackMHeliRotor";
    private static readonly Color ShadowColor = Color.FromHex("#000000");
    private const float ShadowOpacity = 0.22f;

    [Dependency] private IPrototypeManager _proto = default!;

    private readonly BMHelicopterVisualsSystem _system;
    private readonly ShaderInstance? _shadow;
    private bool ShaderMissing => _shadow == null;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

    public BMHelicopterGroundOverlay(BMHelicopterVisualsSystem system)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        if (_proto.TryIndex(RotorShader, out var shader))
            _shadow = shader.InstanceUnique();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye == null || ShaderMissing)
            return false;

        foreach (var fx in _system.Effects)
        {
            if (fx.Map == args.MapId && fx.Spin > BMHelicopterVisualsSystem.RotorSpriteBelow && fx.Highness < 0.98f)
                return true;
        }

        return false;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;

        foreach (var fx in _system.Effects)
        {
            if (fx.Map != args.MapId || fx.Spin <= BMHelicopterVisualsSystem.RotorSpriteBelow || fx.Highness >= 0.98f)
                continue;

            var fade = BMHelicopterVisualsSystem.Smooth(BMHelicopterVisualsSystem.RotorSpriteBelow, BMHelicopterVisualsSystem.RotorSpriteBelow + 0.1f, fx.Spin);
            var opacity = ShadowOpacity * fade * (1f - fx.Highness) * (1f - 0.5f * fx.Lift);
            if (opacity <= 0.01f)
                continue;

            var box = Box2.CenteredAround(fx.RotorGround, new Vector2(fx.ShadowRadius * 2.1f));
            if (!args.WorldAABB.Intersects(box))
                continue;

            var center = Frag(args, fx.RotorGround);
            var axisX = Frag(args, fx.RotorGround + fx.Rotation.RotateVec(Vector2.UnitX)) - center;
            var axisY = Frag(args, fx.RotorGround + fx.Rotation.RotateVec(Vector2.UnitY)) - center;

            if (_shadow == null)
                return;

            _shadow.SetParameter("center", center);
            _shadow.SetParameter("axisX", axisX);
            _shadow.SetParameter("axisY", axisY);
            _shadow.SetParameter("radius", fx.ShadowRadius);
            _shadow.SetParameter("bladeAngle", fx.ShadowAngle);
            _shadow.SetParameter("blur", Math.Clamp(fx.Blur + 0.3f * fx.Lift, 0f, 1f));
            _shadow.SetParameter("opacity", opacity);
            _shadow.SetParameter("bladeColor", ShadowColor);
            _shadow.SetParameter("tipColor", ShadowColor);
            _shadow.SetParameter("shadowMode", 1f);

            handle.UseShader(_shadow);
            handle.DrawRect(box, Color.White);
        }

        handle.UseShader(null);
    }

    internal static Vector2 Frag(in OverlayDrawArgs args, Vector2 world)
    {
        var local = args.Viewport.WorldToLocal(world);
        local.Y = args.Viewport.Size.Y - local.Y;
        return local;
    }
}

public sealed partial class BMHelicopterAirOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> RotorShader = "BlackMHeliRotor";

    private static readonly Color BladeColor = Color.FromHex("#23272a");
    private static readonly Color TipColor = Color.FromHex("#3a3e40");

    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private readonly BMHelicopterVisualsSystem _system;
    private readonly ShaderInstance? _rotor;
    private bool ShaderMissing => _rotor == null;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public BMHelicopterAirOverlay(BMHelicopterVisualsSystem system)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        if (_proto.TryIndex(RotorShader, out var shader))
            _rotor = shader.InstanceUnique();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye == null || ShaderMissing)
            return false;

        foreach (var fx in _system.Effects)
        {
            if (fx.Map == args.MapId && fx.Spin > 0.02f && fx.Alpha > 0.01f)
                return true;
        }

        return false;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;

        foreach (var fx in _system.Effects)
        {
            if (fx.Map != args.MapId || fx.Spin <= 0.02f || fx.Alpha <= 0.01f)
                continue;

            if (!_entManager.TryGetComponent(fx.Uid, out SpriteComponent? sprite) || !sprite.Visible)
                continue;

            DrawRotor(args, handle, fx);
        }

        handle.UseShader(null);
    }

    private void DrawRotor(in OverlayDrawArgs args, DrawingHandleWorld handle, in BMHelicopterFx fx)
    {
        var fade = BMHelicopterVisualsSystem.Smooth(BMHelicopterVisualsSystem.RotorSpriteBelow, BMHelicopterVisualsSystem.RotorSpriteBelow + 0.1f, fx.Spin);
        var opacity = fade * fx.Alpha;
        if (opacity <= 0.01f)
            return;

        var box = Box2.CenteredAround(fx.Rotor, new Vector2(fx.Radius * 2.1f));
        if (!args.WorldAABB.Intersects(box))
            return;

        var center = BMHelicopterGroundOverlay.Frag(args, fx.Rotor);
        var axisX = BMHelicopterGroundOverlay.Frag(args, fx.Rotor + fx.Rotation.RotateVec(Vector2.UnitX)) - center;
        var axisY = BMHelicopterGroundOverlay.Frag(args, fx.Rotor + fx.Rotation.RotateVec(Vector2.UnitY)) - center;

        if (_rotor == null)
            return;

        _rotor.SetParameter("center", center);
        _rotor.SetParameter("axisX", axisX);
        _rotor.SetParameter("axisY", axisY);
        _rotor.SetParameter("radius", fx.Radius);
        _rotor.SetParameter("bladeAngle", fx.BladeAngle);
        _rotor.SetParameter("blur", fx.Blur);
        _rotor.SetParameter("opacity", opacity);
        _rotor.SetParameter("bladeColor", BladeColor);
        _rotor.SetParameter("tipColor", TipColor);
        _rotor.SetParameter("shadowMode", 0f);

        handle.UseShader(_rotor);
        handle.DrawRect(box, Color.White);
    }
}
