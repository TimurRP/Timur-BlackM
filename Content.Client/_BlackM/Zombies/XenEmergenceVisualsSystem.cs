using Content.Client.Graphics;
using Content.Shared._BlackM.Zombies;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Zombies;

public sealed partial class XenEmergenceVisualsSystem : XenEmergenceBlockerSystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private IGameTiming _clock = default!;
    [Dependency] private MetaDataSystem _metadata = default!;

    private const string Pass = "blackm-xen-emergence";
    private static readonly ProtoId<ShaderPrototype> Shader = "BlackMXenEmergence";
    private readonly Dictionary<EntityUid, (SpriteComponent Sprite, ShaderInstance Shader)> _active = new();
    private readonly List<EntityUid> _finished = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<XenEmergingComponent, AfterAutoHandleStateEvent>(OnState);
    }

    public override void Shutdown()
    {
        foreach (var effect in _active.Values)
            _sprites.RemovePostShader(effect.Sprite, Pass);

        _active.Clear();
        base.Shutdown();
    }

    protected override void OnStart(Entity<XenEmergingComponent> ent, ref ComponentStartup args)
    {
        base.OnStart(ent, ref args);
        UpdateEffect(ent);
    }

    private void OnState(Entity<XenEmergingComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (ent.Comp.Running)
            UpdateEffect(ent);
    }

    protected override void OnStop(Entity<XenEmergingComponent> ent, ref ComponentShutdown args)
    {
        base.OnStop(ent, ref args);
        RemoveEffect(ent);
    }

    private void UpdateEffect(Entity<XenEmergingComponent> ent)
    {
        var now = _clock.CurTime - _metadata.GetPauseTime(ent);
        if (ent.Comp.EndTime <= now || !TryComp<SpriteComponent>(ent, out var sprite))
        {
            RemoveEffect(ent);
            return;
        }

        var progress = GetProgress(ent.Comp.EndTime - now);
        if (_active.TryGetValue(ent, out var effect) && ReferenceEquals(effect.Sprite, sprite))
        {
            effect.Shader.SetParameter("progress", progress);
            return;
        }

        RemoveEffect(ent);
        var shader = ProtoMan.Index(Shader).InstanceUnique();
        shader.SetParameter("progress", progress);
        _sprites.SetPostShader(sprite, new SpriteComponent.PostShaderArgs(Pass, shader)
        {
            Before = ContentPostShaderIds.BeforeOutlines,
        });
        _active.Add(ent, (sprite, shader));
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var now = _clock.CurTime;
        _finished.Clear();

        foreach (var (uid, effect) in _active)
        {
            if (!TryComp<XenEmergingComponent>(uid, out var emerging) ||
                !TryComp<SpriteComponent>(uid, out var sprite) || !ReferenceEquals(sprite, effect.Sprite))
            {
                _finished.Add(uid);
                continue;
            }

            var remaining = emerging.EndTime + _metadata.GetPauseTime(uid) - now;
            if (remaining <= TimeSpan.Zero)
                _finished.Add(uid);
            else
                effect.Shader.SetParameter("progress", GetProgress(remaining));
        }

        foreach (var uid in _finished)
            RemoveEffect(uid);
    }

    private void RemoveEffect(EntityUid uid)
    {
        if (_active.Remove(uid, out var effect))
            _sprites.RemovePostShader(effect.Sprite, Pass);
    }

    private static float GetProgress(TimeSpan remaining)
        => (float) Math.Clamp(1d - remaining / XenEmergingComponent.Duration, 0d, 1d);
}
