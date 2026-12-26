using System.Numerics;
using Content.Shared._BlackM.Shove;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Shove;

public sealed partial class ShoveVisualsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    private const float LungeLength = 0.38f;

    private readonly Dictionary<EntityUid, ShovePlayback> _playbacks = new();
    private readonly Dictionary<EntityUid, AppliedMatrix> _matrices = new();
    private readonly List<EntityUid> _finished = new();

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(AnimationPlayerSystem));
        SubscribeNetworkEvent<ShoveAnimationEvent>(OnAnimation);
        SubscribeNetworkEvent<ShoveLungeEvent>(OnLunge);
    }

    public override void Shutdown()
    {
        foreach (var applied in _matrices.Values)
            Restore(applied);

        _playbacks.Clear();
        _matrices.Clear();
        base.Shutdown();
    }

    private void OnAnimation(ShoveAnimationEvent ev)
    {
        if (!TryGetEntity(ev.Target, out var target) || TerminatingOrDeleted(target.Value))
            return;

        _playbacks[target.Value] = new ShovePlayback(_timing.RealTime,
            ev.Length,
            ev.Style,
            SafeDirection(ev.Direction),
            ev.Intensity,
            ev.Squash,
            ev.HopHeight,
            Math.Max(ev.Spins, 0));
    }

    private void OnLunge(ShoveLungeEvent ev)
    {
        if (!TryGetEntity(ev.Performer, out var performer) || TerminatingOrDeleted(performer.Value))
            return;

        _playbacks[performer.Value] = new ShovePlayback(_timing.RealTime,
            LungeLength,
            null,
            SafeDirection(ev.Direction),
            ev.Intensity,
            1f,
            0f,
            0);
    }

    public override void FrameUpdate(float frameTime)
    {
        UpdatePlaybacks(_timing.RealTime);
    }

    private void UpdatePlaybacks(TimeSpan now)
    {
        _finished.Clear();

        foreach (var (uid, playback) in _playbacks)
        {
            if (TerminatingOrDeleted(uid) || !TryComp<SpriteComponent>(uid, out var sprite))
            {
                _finished.Add(uid);
                continue;
            }

            var progress = (float) ((now - playback.Start).TotalSeconds / playback.Length);
            if (progress >= 1f)
            {
                _finished.Add(uid);
                continue;
            }

            var basis = sprite.LocalMatrix;
            if (_matrices.TryGetValue(uid, out var previous) &&
                ReferenceEquals(sprite, previous.Sprite) && basis.Equals(previous.Applied))
                basis = previous.Basis;

            var pose = playback.Style is { } style
                ? ShovePoses.Evaluate(style, Math.Clamp(progress, 0f, 1f), playback)
                : ShovePoses.Lunge(Math.Clamp(progress, 0f, 1f), playback);

            var applied = basis * pose.ToMatrix(playback.Angle);
            applied.Translation = basis.Translation + pose.Offset;
            sprite.LocalMatrix = applied;
            _matrices[uid] = new AppliedMatrix(sprite, basis, applied);
        }

        foreach (var uid in _finished)
        {
            _playbacks.Remove(uid);
            if (_matrices.Remove(uid, out var applied))
                Restore(applied);
        }
    }

    private static Vector2 SafeDirection(Vector2 direction)
    {
        return direction.LengthSquared() > 0.0001f ? Vector2.Normalize(direction) : new Vector2(1f, 0f);
    }

    private static void Restore(AppliedMatrix applied)
    {
        if (!applied.Sprite.Deleted && applied.Sprite.LocalMatrix.Equals(applied.Applied))
            applied.Sprite.LocalMatrix = applied.Basis;
    }

    private readonly record struct AppliedMatrix(SpriteComponent Sprite, Matrix3x2 Basis, Matrix3x2 Applied);
}

public readonly record struct ShovePlayback(
    TimeSpan Start,
    float Length,
    ShoveStyle? Style,
    Vector2 Direction,
    float Intensity,
    float Squash,
    float HopHeight,
    int Spins)
{
    public float Angle => MathF.Atan2(Direction.Y, Direction.X);
    public float Side => Direction.X >= 0f ? -1f : 1f;
}
