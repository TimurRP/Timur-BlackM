using Content.Shared._BlackM.Fabricator;
using Robust.Client.GameObjects;

namespace Content.Client._BlackM.Fabricator;

public sealed partial class BlackMFabricatorVisualizerSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    private const float Sensor = 0.245f;
    private const float Open = 0.59f;
    private readonly Dictionary<EntityUid, Motion> _motions = new();

    private sealed class Motion
    {
        public BlackMFabricatorPhase Target;
        public float Position;
        public string State = "off";
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BlackMFabricatorComponent, AppearanceChangeEvent>(OnAppearance);
        SubscribeLocalEvent<BlackMFabricatorComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnShutdown(Entity<BlackMFabricatorComponent> ent, ref ComponentShutdown args)
    {
        _motions.Remove(ent.Owner);
    }

    private void OnAppearance(Entity<BlackMFabricatorComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null ||
            !_appearance.TryGetData<BlackMFabricatorPhase>(ent.Owner, BlackMFabricatorVisuals.Phase,
                out var phase, args.Component))
            return;

        if (!_motions.TryGetValue(ent.Owner, out var motion))
        {
            motion = new Motion();
            _motions.Add(ent.Owner, motion);
        }

        motion.Target = phase;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        foreach (var (uid, motion) in _motions)
        {
            var target = motion.Target switch
            {
                BlackMFabricatorPhase.Off => 0f,
                BlackMFabricatorPhase.Sensor => Sensor,
                _ => Open,
            };

            var position = motion.Position + Math.Clamp(target - motion.Position, -frameTime, frameTime);
            var state = position < target ? "opening" : position > target ? "closing" :
                motion.Target switch
                {
                    BlackMFabricatorPhase.Building => "building",
                    BlackMFabricatorPhase.Open => "idle",
                    BlackMFabricatorPhase.Sensor => "opening",
                    _ => "off",
                };

            if (motion.Position == position && motion.State == state ||
                !TryComp<SpriteComponent>(uid, out var sprite))
                continue;

            Entity<SpriteComponent?> visual = (uid, sprite);
            if (motion.State != state)
            {
                motion.State = state;
                _sprites.LayerSetRsiState(visual, 0, state);
                _sprites.LayerSetAutoAnimated(visual, 0, state == "building");
                _sprites.LayerSetAnimationTime(visual, 0, 0f);

                var lit = state is "idle" or "building";
                _sprites.LayerSetVisible(visual, 1, lit);
                if (lit)
                {
                    _sprites.LayerSetRsiState(visual, 1, state == "building" ? "unlit-building" : "unlit");
                    _sprites.LayerSetAnimationTime(visual, 1, 0f);
                }
            }

            motion.Position = position;
            if (state is "opening" or "closing")
                _sprites.LayerSetAnimationTime(visual, 0, state == "closing" ? Open - position : position);
        }
    }
}
