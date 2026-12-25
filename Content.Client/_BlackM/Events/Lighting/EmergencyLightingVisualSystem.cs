using Content.Client.Light.Components;
using Content.Shared._BlackM.Events.Lighting;
using Content.Shared.Light;
using Content.Shared.Light.Components;
using Robust.Client.GameObjects;

namespace Content.Client._BlackM.Events.Lighting;

public sealed partial class EmergencyLightingVisualSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private readonly Dictionary<EntityUid, (Enum Key, Color Color)> _tints = new();
    private readonly List<EntityUid> _stale = new();

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(AppearanceSystem));
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<EmergencyLightingFixtureComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out _, out var sprite))
        {
            Enum key = HasComp<EmergencyLightComponent>(uid)
                ? EmergencyLightVisualLayers.LightOn
                : PoweredLightLayers.Glow;

            if (!_sprite.TryGetLayer((uid, sprite), key, out var layer, false))
                continue;

            var tint = EmergencyLightingFixtureComponent.Tint.WithAlpha(layer.Color.A);
            if (!_tints.ContainsKey(uid) || layer.Color != tint)
                _tints[uid] = (key, layer.Color);

            if (layer.Color != tint)
                _sprite.LayerSetColor(layer, tint);
        }

        _stale.Clear();
        foreach (var (uid, saved) in _tints)
        {
            if (HasComp<EmergencyLightingFixtureComponent>(uid))
                continue;

            _stale.Add(uid);
            if (!TryComp<SpriteComponent>(uid, out var sprite) ||
                !_sprite.TryGetLayer((uid, sprite), saved.Key, out var layer, false))
                continue;

            if (layer.Color != EmergencyLightingFixtureComponent.Tint.WithAlpha(layer.Color.A))
                continue;

            var restore = saved.Color;
            if ((HasComp<PoweredLightComponent>(uid) || HasComp<EmergencyLightComponent>(uid)) &&
                TryComp<PointLightComponent>(uid, out var light))
            {
                var color = light.Color;
                restore = color.WithAlpha(saved.Color.A);
            }

            _sprite.LayerSetColor(layer, restore);
        }

        foreach (var uid in _stale)
            _tints.Remove(uid);
    }
}
