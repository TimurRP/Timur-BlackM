using System.Numerics;
using Content.Client.Graphics;
using Content.Shared._BlackM.Resin;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Resin;

public sealed partial class BlackMResinVisualsSystem : EntitySystem
{
    private const string Dissolve = "BlackMResinDissolve";
    private static readonly ProtoId<ShaderPrototype> DissolveShader = Dissolve;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BlackMResinDissolvingComponent, ComponentStartup>(OnStart);
        SubscribeLocalEvent<BlackMResinDissolvingComponent, BeforePostShaderRenderEvent>(OnRender);
        SubscribeLocalEvent<BlackMResinDissolvingComponent, ComponentShutdown>(OnEnd);
        SubscribeLocalEvent<BlackMResinEmergingComponent, ComponentShutdown>(OnLanded);
    }

    private void OnStart(Entity<BlackMResinDissolvingComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var shader = ProtoMan.Index(DissolveShader).InstanceUnique();
        _sprites.SetPostShader((ent.Owner, sprite), new SpriteComponent.PostShaderArgs(Dissolve, shader)
        {
            Before = ContentPostShaderIds.BeforeOutlines,
            RaiseShaderEvent = true,
        });
    }

    private void OnRender(Entity<BlackMResinDissolvingComponent> ent, ref BeforePostShaderRenderEvent args)
    {
        if (args.Id == Dissolve)
            args.Shader.SetParameter("progress", Progress(ent.Comp.EndTime, BlackMResinDissolvingComponent.Duration));
    }

    private void OnEnd(Entity<BlackMResinDissolvingComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<SpriteComponent>(ent, out var sprite))
            _sprites.RemovePostShader((ent.Owner, sprite), Dissolve);
    }

    private float Progress(TimeSpan endTime, TimeSpan duration)
    {
        return Math.Clamp(1f - (float) ((endTime - _timing.CurTime) / duration), 0f, 1f);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var query = EntityQueryEnumerator<BlackMResinEmergingComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var drop, out var sprite))
        {
            var t = Progress(drop.EndTime, BlackMResinEmergingComponent.Duration);
            var bounce = MathF.Sin(MathF.PI * t);
            var height = 0.44f * bounce + 0.05f * MathF.Sin(2f * MathF.PI * t);
            var size = 0.24f + 0.76f * MathF.Min(1f, t * 3f) + 0.12f * bounce;
            _sprites.SetOffset((uid, sprite), new Vector2(0f, height));
            _sprites.SetScale((uid, sprite), new Vector2(size));
        }
    }

    private void OnLanded(Entity<BlackMResinEmergingComponent> ent, ref ComponentShutdown args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        _sprites.SetOffset((ent.Owner, sprite), Vector2.Zero);
        _sprites.SetScale((ent.Owner, sprite), Vector2.One);
    }
}
