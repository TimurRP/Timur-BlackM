using System.Numerics;
using Content.Shared._BlackM.Monorail;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Monorail;

public sealed partial class MonorailTumbleVisualsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    private readonly Dictionary<EntityUid, TumblePlayback> _playbacks = new();
    private readonly Dictionary<EntityUid, TumbleMatrix> _matrices = new();

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(AnimationPlayerSystem));
        SubscribeLocalEvent<MonorailTumbleComponent, AfterAutoHandleStateEvent>(OnTumbleState);
        SubscribeLocalEvent<MonorailTumbleComponent, ComponentShutdown>(OnTumbleShutdown);
        SubscribeLocalEvent<SpriteComponent, ComponentShutdown>(OnSpriteShutdown);
    }

    public override void Shutdown()
    {
        foreach (var applied in _matrices.Values)
            Restore(applied);

        _playbacks.Clear();
        _matrices.Clear();
        base.Shutdown();
    }

    private void OnTumbleState(Entity<MonorailTumbleComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        var start = ent.Comp.StartedAt;
        if (_playbacks.TryGetValue(ent.Owner, out var previous) && previous.ServerStart == start)
            return;

        var age = _timing.CurTime - start;
        var localStart = age >= MonorailTumbleComponent.Duration
            ? (TimeSpan?) null
            : _timing.RealTime - (age > TimeSpan.Zero ? age : TimeSpan.Zero);
        _playbacks[ent.Owner] = new TumblePlayback(start, localStart);
    }

    public override void FrameUpdate(float frameTime)
    {
        var now = _timing.RealTime;
        var duration = MonorailTumbleComponent.Duration.TotalSeconds;
        var query = EntityQueryEnumerator<MonorailTumbleComponent, SpriteComponent, MetaDataComponent>();

        while (query.MoveNext(out var uid, out var tumble, out var sprite, out var meta))
        {
            if ((meta.Flags & MetaDataFlags.Detached) != 0 ||
                !_playbacks.TryGetValue(uid, out var playback) ||
                playback.LocalStart is not { } start)
            {
                Restore(uid);
                continue;
            }

            var progress = (now - start).TotalSeconds / duration;
            if (progress is < 0d or >= 1d)
            {
                Restore(uid);
                continue;
            }

            var basis = sprite.LocalMatrix;
            if (_matrices.TryGetValue(uid, out var previous) &&
                ReferenceEquals(sprite, previous.Sprite) && basis.Equals(previous.Applied))
                basis = previous.Basis;

            var direction = tumble.Side < 0f ? -1f : 1f;
            var rotation = Matrix3x2.CreateRotation(direction * MathF.Tau * GetTurns((float) progress));
            var applied = basis * rotation;
            applied.Translation = basis.Translation;
            sprite.LocalMatrix = applied;
            _matrices[uid] = new TumbleMatrix(sprite, basis, applied);
        }
    }

    private static float GetTurns(float progress)
    {
        const float settle = 0.82f;
        const float overshoot = 1f / 18f;
        var t = progress < settle ? progress / settle : (progress - settle) / (1f - settle);
        var smooth = t * t * (3f - 2f * t);
        return progress < settle ? (1f + overshoot) * smooth : 1f + overshoot * (1f - smooth);
    }

    private void OnTumbleShutdown(Entity<MonorailTumbleComponent> ent, ref ComponentShutdown args)
    {
        _playbacks.Remove(ent.Owner);
        Restore(ent.Owner);
    }

    private void OnSpriteShutdown(Entity<SpriteComponent> ent, ref ComponentShutdown args)
    {
        _matrices.Remove(ent.Owner);
    }

    private void Restore(EntityUid uid)
    {
        if (_matrices.Remove(uid, out var applied))
            Restore(applied);
    }

    private static void Restore(TumbleMatrix applied)
    {
        if (!applied.Sprite.Deleted && applied.Sprite.LocalMatrix.Equals(applied.Applied))
            applied.Sprite.LocalMatrix = applied.Basis;
    }

    private readonly record struct TumblePlayback(TimeSpan ServerStart, TimeSpan? LocalStart);
    private readonly record struct TumbleMatrix(SpriteComponent Sprite, Matrix3x2 Basis, Matrix3x2 Applied);
}
