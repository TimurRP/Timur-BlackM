using System.Numerics;
using Content.Shared._BlackM.Shot;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Shot;

public sealed partial class ShotOverlay : Overlay
{
    [Dependency] private IRobustRandom _random = default!;

    private const int MaxPuffs = 128;
    private const float SmokeLifetime = 0.44f;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    private static readonly Color ProjectileGlowColor = Color.FromHex("#FFB86A").WithAlpha(0.21f);

    private readonly Texture _projectileGlow;
    private readonly Texture _trailWisp;
    private readonly Texture[][] _smokeFrames = new Texture[4][];
    private readonly List<Puff> _puffs = new();
    private readonly Dictionary<EntityUid, ShotState> _states;
    private readonly IShotWorld _world;

    private sealed class Puff
    {
        public MapId Map;
        public Vector2 Origin;
        public Vector2 Drift;
        public Texture[] Frames = default!;
        public Color Color;
        public float Scale;
        public float Rotation;
        public float Age;
    }

    public ShotOverlay(IResourceCache cache, Dictionary<EntityUid, ShotState> states, IShotWorld world)
    {
        IoCManager.InjectDependencies(this);
        _states = states;
        _world = world;

        var effects = cache.GetResource<RSIResource>("/Textures/_BlackM/Effects/Explosion/fx.rsi").RSI;
        _projectileGlow = effects["glow"].GetFrames(default)[0];

        var trail = cache.GetResource<RSIResource>("/Textures/_BlackM/Effects/Shot/trail.rsi").RSI;
        _trailWisp = trail["wisp1"].GetFrames(default)[0];

        var smoke = cache.GetResource<RSIResource>("/Textures/_BlackM/Effects/Shot/smoke.rsi").RSI;
        for (var i = 0; i < _smokeFrames.Length; i++)
            _smokeFrames[i] = smoke[$"puff{i + 1}"].GetFrames(default);
    }

    public void AddMuzzleSmoke(MapId map, Vector2 origin, Vector2 direction, ShotComponent shot)
    {
        if (_puffs.Count >= MaxPuffs || shot.SmokeScale <= 0f || shot.SmokeAlpha <= 0f)
            return;

        _puffs.Add(new Puff
        {
            Map = map,
            Origin = origin,
            Drift = direction * 0.14f + Vector2.UnitY * 0.07f,
            Frames = _smokeFrames[_random.Next(_smokeFrames.Length)],
            Color = shot.SmokeColor.WithAlpha(Math.Clamp(shot.SmokeAlpha, 0f, 1f)),
            Scale = shot.SmokeScale * _random.NextFloat(0.95f, 1.12f),
            Rotation = _random.NextFloat(MathF.Tau),
        });
    }

    public void ClearSmoke()
    {
        _puffs.Clear();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        foreach (var puff in _puffs)
            puff.Age += args.DeltaSeconds;

        _puffs.RemoveAll(puff => puff.Age >= SmokeLifetime);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var view = args.WorldAABB.Enlarged(1f);

        foreach (var puff in _puffs)
        {
            if (puff.Map != args.MapId || !view.Contains(puff.Origin) || !_world.Visible(puff.Map, puff.Origin))
                continue;

            var progress = puff.Age / SmokeLifetime;
            var frame = Math.Clamp((int) (progress * puff.Frames.Length), 1, puff.Frames.Length - 1);
            var center = puff.Origin + puff.Drift * progress;
            var size = new Vector2(puff.Scale * (0.65f + 0.55f * progress));
            var fade = 1f - progress;

            handle.SetTransform(Matrix3Helpers.CreateTransform(center, puff.Rotation));
            handle.DrawTextureRect(puff.Frames[frame], Box2.CenteredAround(Vector2.Zero, size),
                puff.Color.WithAlpha(puff.Color.A * fade));
        }

        foreach (var shot in _states.Values)
        {
            if (!shot.HasTrail || shot.Map != args.MapId ||
                !view.Contains(shot.Pos) || !_world.Visible(shot.Map, shot.Pos))
                continue;

            DrawProjectileSmoke(handle, shot);
            if (shot.Comp.Light)
            {
                handle.SetTransform(Matrix3x2.Identity);
                handle.DrawTextureRect(_projectileGlow, Box2.CenteredAround(shot.Pos, new Vector2(0.45f)),
                    ProjectileGlowColor);
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    private void DrawProjectileSmoke(DrawingHandleWorld handle, ShotState shot)
    {
        var length = MathF.Min(0.46f, shot.Dist);
        if (length < 0.04f)
            return;

        const float gap = 0.08f;
        var center = shot.Pos - shot.Dir * (gap + length * 0.5f);
        var rotation = MathF.Atan2(shot.Dir.Y, shot.Dir.X);
        var color = shot.Comp.SmokeColor.WithAlpha(Math.Clamp(shot.Comp.SmokeAlpha * 0.55f, 0f, 1f));

        handle.SetTransform(Matrix3Helpers.CreateTransform(center, rotation));
        handle.DrawTextureRect(_trailWisp, Box2.CenteredAround(Vector2.Zero, new Vector2(length, 0.14f)), color);
    }
}
