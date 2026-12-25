using System.Numerics;
using Content.Shared._BlackM.ZenRift;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.ZenRift;

public sealed partial class ZenRiftVisualsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;

    private const float MinimumSpriteScale = 0.04f;

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ZenRiftVisualsComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var visuals, out var sprite))
        {
            var elapsed = (float) (now - visuals.PhaseStart).TotalSeconds;
            var duration = MathF.Max(0.01f, (float) visuals.PhaseDuration.TotalSeconds);
            var t = Math.Clamp(elapsed / duration, 0f, 1f);
            var eased = t * t * (3f - 2f * t);
            var time = now.TotalSeconds;
            var pulse = (float) Math.Sin(time * 3.1d);

            float scale;
            float width;
            float alpha;
            float energy;

            switch (visuals.Phase)
            {
                case ZenRiftPhase.Opening:
                    scale = 0.43f + 0.57f * eased;
                    width = 0.62f + 0.38f * eased;
                    alpha = 0.65f + 0.35f * eased;
                    energy = 0.45f + 1.25f * eased;
                    break;
                case ZenRiftPhase.Active:
                    scale = 1f;
                    width = 1f;
                    alpha = 1f;
                    energy = 1.7f;
                    break;
                default:
                    var remaining = 1f - eased;
                    scale = remaining;
                    width = 0.24f + 0.76f * remaining;
                    alpha = remaining;
                    energy = 1.7f * remaining;
                    break;
            }

            scale *= visuals.MaxScale * (1f + 0.025f * pulse);
            var sway = 4f * (float) Math.Sin(time * visuals.SpinSpeed * Math.PI / 180d);
            var safeScale = new Vector2(MathF.Max(MinimumSpriteScale, scale * width), MathF.Max(MinimumSpriteScale, scale));
            _sprite.SetScale((uid, sprite), safeScale);
            _sprite.SetRotation((uid, sprite), Angle.FromDegrees(sway));
            _sprite.SetColor((uid, sprite), sprite.Color.WithAlpha(alpha));
            _sprite.SetVisible((uid, sprite), alpha > 1f / 255f);

            if (_lights.TryGetLight(uid, out var light))
                _lights.SetEnergy(uid, MathF.Round(energy * (1f + 0.12f * pulse) * 12f) / 12f, light);
        }
    }
}
