using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Hunger;

public sealed partial class HungerVignetteOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> Shader = "BlackMHungerVignette";

    private const float PulseSpeed = 1.4f;
    private const float PulseDepth = 0.06f;

    [Dependency] private IEntityManager _entity = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototype = default!;

    private readonly ShaderInstance _shader;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public float Severity;
    public Vector2 Alpha;
    public Vector2 InnerRadius;
    public Vector2 OuterRadius;
    public Color Color = Color.Black;

    public HungerVignetteOverlay()
    {
        IoCManager.InjectDependencies(this);
        _shader = _prototype.Index(Shader).InstanceUnique();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return Severity > 0.001f &&
               _entity.TryGetComponent(_player.LocalEntity, out EyeComponent? eye) &&
               args.Viewport.Eye == eye.Eye;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var severity = MathF.Sqrt(Math.Clamp(Severity, 0f, 1f));
        var pulse = 0.5f + 0.5f * MathF.Sin((float) _timing.RealTime.TotalSeconds * PulseSpeed);
        var alpha = MathHelper.Lerp(Alpha.X, Alpha.Y, severity) * (1f - PulseDepth * severity * pulse);
        var inner = MathHelper.Lerp(InnerRadius.X, InnerRadius.Y, severity);
        var outer = MathF.Max(inner + 0.01f, MathHelper.Lerp(OuterRadius.X, OuterRadius.Y, severity));

        _shader.SetParameter("tint", new Vector3(Color.R, Color.G, Color.B));
        _shader.SetParameter("strength", alpha * MathF.Min(1f, Severity * 5f));
        _shader.SetParameter("innerRadius", inner);
        _shader.SetParameter("outerRadius", outer);

        var handle = args.WorldHandle;
        handle.UseShader(_shader);
        handle.DrawRect(args.WorldBounds, Color.White);
        handle.UseShader(null);
    }
}
