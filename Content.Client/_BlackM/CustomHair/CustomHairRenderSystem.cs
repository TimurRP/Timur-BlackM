using Content.Client.Body;
using Content.Shared._BlackM.CustomHair;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._BlackM.CustomHair;

public sealed partial class CustomHairRenderSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private IDependencyCollection _dependencies = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private CustomHairClientSystem _assets = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const string LayerKey = "custom-hair-drawing";
    private const int AtlasLimit = 256;
    private static readonly ResPath Marker = new("/Textures/_BlackM/Mobs/Customization/hair_directions.rsi");
    private readonly Dictionary<string, Atlas> _atlases = new(StringComparer.Ordinal);
    private readonly Dictionary<EntityUid, Binding> _bindings = new();
    private readonly Dictionary<EntityUid, Binding> _owners = new();
    private readonly Dictionary<string, string[]> _markingKeys = new(StringComparer.Ordinal);
    private readonly HashSet<EntityUid> _seen = new();
    private readonly List<EntityUid> _stale = new();
    private readonly HashSet<RSI> _liveRsi = new();
    private TimeSpan _nextSweep;
    private TimeSpan _nextReconcile;
    private bool _dirty = true;
    private static readonly TimeSpan ReconcileInterval = TimeSpan.FromSeconds(0.5);

    private sealed record Atlas(OwnedTexture Texture, RSI Sprite);
    private sealed class Binding
    {
        public EntityUid Body;
        public Guid Style;
        public int Revision;
        public string Hash = "";
        public bool Applied;
        public TimeSpan RequestAfter;
        public readonly HashSet<string> Hidden = new(StringComparer.Ordinal);
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CustomHairAppearanceChangedEvent>(_ => _dirty = true);
        SubscribeLocalEvent<CustomHairAppearanceComponent, ComponentStartup>((_, _, _) => _dirty = true);
        SubscribeLocalEvent<CustomHairAppearanceComponent, ComponentShutdown>((_, _, _) => _dirty = true);
        SubscribeLocalEvent<CustomHairAppearanceComponent, AfterAutoHandleStateEvent>(Invalidate);
        SubscribeLocalEvent<CustomHairAppearanceComponent, OrganGotInsertedEvent>(Invalidate);
        SubscribeLocalEvent<CustomHairAppearanceComponent, OrganGotRemovedEvent>(Invalidate);
        SubscribeLocalEvent<CustomHairAppearanceComponent, BodyRelayedEvent<HumanoidLayerVisibilityChangedEvent>>(Invalidate);
        SubscribeLocalEvent<CustomHairAppearanceComponent, BodyRelayedEvent<ApplyOrganMarkingsEvent>>(Invalidate);
        _assets.CacheCleared += Clear;
        _assets.PixelsReceived += OnPixels;
    }

    private void Invalidate<T>(Entity<CustomHairAppearanceComponent> entity, ref T args) => _dirty = true;

    private void OnPixels(string hash)
    {
        _dirty = true;
        foreach (var binding in _bindings.Values)
        {
            if (binding.Hash == hash)
                binding.RequestAfter = TimeSpan.Zero;
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var now = _timing.RealTime;
        if (!_dirty && now < _nextReconcile)
            return;
        _dirty = false;
        _nextReconcile = now + ReconcileInterval;
        _seen.Clear();
        var heads = AllEntityQuery<CustomHairAppearanceComponent, OrganComponent>();
        while (heads.MoveNext(out var head, out var style, out var organ))
        {
            if (style.StyleId == Guid.Empty || style.Revision <= 0 || string.IsNullOrEmpty(style.AssetHash) ||
                organ.Body is not { } body || !TryComp(body, out MetaDataComponent? meta) ||
                (meta.Flags & MetaDataFlags.Detached) != 0 || !TryComp<HumanoidProfileComponent>(body, out var human) ||
                human.Species != "Human" || !TryComp<SpriteComponent>(body, out var sprite) ||
                HasComp<StaticBodyVisualsComponent>(body) ||
                !_sprites.LayerMapTryGet((body, sprite), HumanoidVisualLayers.Hair, out var anchor, false))
                continue;

            _seen.Add(head);
            if (!_bindings.TryGetValue(head, out var binding))
                _bindings.Add(head, binding = new Binding());
            if (binding.Body != body || binding.Style != style.StyleId || binding.Hash != style.AssetHash || binding.Revision != style.Revision)
            {
                Restore(binding);
                binding.Body = body;
                binding.Style = style.StyleId;
                binding.Revision = style.Revision;
                binding.Hash = style.AssetHash;
                binding.RequestAfter = TimeSpan.Zero;
            }

            if (!_atlases.TryGetValue(binding.Hash, out var atlas))
            {
                if (now < binding.RequestAfter)
                    continue;
                if (!_assets.TryGetPixels(binding.Hash, out var pixels))
                {
                    if (IsClientSide(body))
                        _assets.RequestOwn(binding.Style, binding.Hash);
                    else
                        _assets.RequestHead(GetNetEntity(body), GetNetEntity(head), binding.Hash);
                    binding.RequestAfter = now + TimeSpan.FromSeconds(1);
                    continue;
                }
                if (_atlases.Count >= AtlasLimit && !Evict(now))
                {
                    binding.RequestAfter = now + TimeSpan.FromSeconds(1);
                    continue;
                }
                atlas = MakeAtlas(pixels);
                if (atlas == null)
                {
                    binding.RequestAfter = now + TimeSpan.FromSeconds(30);
                    continue;
                }
                _atlases.Add(binding.Hash, atlas);
            }
            Draw(head, body, sprite, anchor, binding, atlas);
        }

        _stale.Clear();
        foreach (var (head, binding) in _bindings)
        {
            if (_seen.Contains(head))
                continue;
            Restore(binding);
            _stale.Add(head);
        }
        foreach (var head in _stale)
            _bindings.Remove(head);
    }

    private void Draw(EntityUid head, EntityUid body, SpriteComponent sprite, int anchor, Binding binding, Atlas atlas)
    {
        if (_owners.TryGetValue(body, out var previous) && previous != binding)
            Restore(previous);
        _owners[body] = binding;
        if (!_sprites.LayerMapTryGet((body, sprite), LayerKey, out var layer, false))
        {
            layer = _sprites.AddRsiLayer((body, sprite), "directions", atlas.Sprite, anchor + 1);
            if (layer < 0)
                return;
            _sprites.LayerMapSet((body, sprite), LayerKey, layer);
        }
        if (!_sprites.TryGetLayer((body, sprite), layer, out var drawing, false))
            return;
        if (_sprites.LayerGetEffectiveRsi((body, sprite), layer) != atlas.Sprite)
            _sprites.LayerSetRsi(drawing, atlas.Sprite, "directions");

        var visible = HairVisible(body, sprite);
        if (drawing.Visible != visible)
            _sprites.LayerSetVisible((body, sprite), layer, visible);
        binding.Applied = true;

        if (!TryComp<VisualOrganMarkingsComponent>(head, out var markings))
            return;
        var appliedMarkings = markings.Markings;
        if (!appliedMarkings.TryGetValue(HumanoidVisualLayers.Hair, out var hair))
            return;
        foreach (var marking in hair)
        {
            if (!_markingKeys.TryGetValue(marking.MarkingId, out var keys))
            {
                if (!_prototypes.TryIndex<MarkingPrototype>(marking.MarkingId, out var proto) || proto.BodyPart != HumanoidVisualLayers.Hair)
                    continue;
                keys = new string[proto.Sprites.Count];
                for (var i = 0; i < keys.Length; i++)
                    keys[i] = proto.Sprites[i].GetLayerID(proto.ID);
                _markingKeys.Add(marking.MarkingId, keys);
            }
            foreach (var key in keys)
            {
                if (!_sprites.TryGetLayer((body, sprite), key, out var original, false))
                    continue;
                binding.Hidden.Add(key);
                if (original.Visible)
                    _sprites.LayerSetVisible((body, sprite), key, false);
            }
        }
    }

    private bool HairVisible(EntityUid body, SpriteComponent sprite)
    {
        if (!_sprites.TryGetLayer((body, sprite), HumanoidVisualLayers.Hair, out var anchor, false) || !anchor.Visible)
            return false;
        if (!TryComp<HideableHumanoidLayersComponent>(body, out var hidden))
            return true;
        var hiddenLayers = hidden.HiddenLayers;
        return !hiddenLayers.ContainsKey(HumanoidVisualLayers.Hair);
    }

    private void Restore(Binding binding)
    {
        if (!binding.Applied)
            return;
        _owners.Remove(binding.Body);
        if (TryComp<SpriteComponent>(binding.Body, out var sprite))
        {
            _sprites.RemoveLayer((binding.Body, sprite), LayerKey, false);
            var visible = HairVisible(binding.Body, sprite);
            foreach (var key in binding.Hidden)
            {
                if (_sprites.TryGetLayer((binding.Body, sprite), key, out var original, false) && original.Visible != visible)
                    _sprites.LayerSetVisible((binding.Body, sprite), key, visible);
            }
        }
        binding.Applied = false;
        binding.Hidden.Clear();
    }

    private Atlas? MakeAtlas(byte[] pixels)
    {
        const int size = HairPixelCodec.Size;
        const int directions = HairPixelCodec.Directions;
        OwnedTexture? sheet = null;
        try
        {
            var loaded = CreateSheet(_dependencies);
            var rsi = loaded.Sprite;
            sheet = loaded.Texture;
            var frames = rsi["directions"].Icons;
            var frame = new Rgba32[size * size];
            for (var direction = 0; direction < directions; direction++)
            {
                var position = (Vector2i) frames[direction][0].SubRegion.TopLeft;
                for (var y = 0; y < size; y++)
                {
                    for (var x = 0; x < size; x++)
                    {
                        var index = HairPixelCodec.IndexAt(pixels, direction, x, y);
                        if (index == 0)
                        {
                            frame[y * size + x] = default;
                            continue;
                        }
                        var offset = 2 + 3 * (index - 1);
                        frame[y * size + x] = new Rgba32(pixels[offset], pixels[offset + 1], pixels[offset + 2], 255);
                    }
                }
                sheet.SetSubImage(position, (size, size), new ReadOnlySpan<Rgba32>(frame));
            }
            return new Atlas(sheet, rsi);
        }
        catch (Exception exception)
        {
            sheet?.Dispose();
            Log.Error($"Cannot build a native hair sprite: {exception}");
            return null;
        }
    }

    internal static (RSI Sprite, OwnedTexture Texture) CreateSheet(IDependencyCollection dependencies)
    {
        var resource = new RSIResource();
        resource.Load(dependencies, Marker);
        var rsi = resource.RSI;
        var state = rsi["directions"];
        var frames = state.Icons;
        var sheet = (OwnedTexture) frames[0][0].SourceTexture;
        try
        {
            if (frames.Length != HairPixelCodec.Directions || state.Size != new Vector2i(HairPixelCodec.Size, HairPixelCodec.Size))
                throw new InvalidOperationException("Invalid hair template dimensions.");
            var origins = new HashSet<Vector2i>();
            foreach (var direction in frames)
            {
                var slot = direction[0];
                if (slot.SourceTexture != sheet || !origins.Add((Vector2i) slot.SubRegion.TopLeft))
                    throw new InvalidOperationException("Hair template directions must occupy distinct regions on one sheet.");
            }
            return (rsi, sheet);
        }
        catch
        {
            sheet.Dispose();
            throw;
        }
    }

    private bool Evict(TimeSpan now)
    {
        if (now < _nextSweep)
            return false;
        _nextSweep = now + TimeSpan.FromSeconds(1);
        _liveRsi.Clear();
        var sprites = AllEntityQuery<SpriteComponent>();
        while (sprites.MoveNext(out var uid, out var sprite))
        {
            if (_sprites.LayerMapTryGet((uid, sprite), LayerKey, out var layer, false) &&
                _sprites.LayerGetEffectiveRsi((uid, sprite), layer) is { } rsi)
                _liveRsi.Add(rsi);
        }
        string? victim = null;
        foreach (var (hash, atlas) in _atlases)
        {
            if (_liveRsi.Contains(atlas.Sprite))
                continue;
            victim = hash;
            break;
        }
        _liveRsi.Clear();
        if (victim == null)
            return false;
        var old = _atlases[victim];
        _atlases.Remove(victim);
        old.Texture.Dispose();
        _nextSweep = TimeSpan.Zero;
        return true;
    }

    private void Clear()
    {
        foreach (var binding in _bindings.Values)
            Restore(binding);
        _bindings.Clear();
        _owners.Clear();
        _nextReconcile = TimeSpan.Zero;
        _dirty = true;
        if (_atlases.Count != 0)
        {
            var sprites = AllEntityQuery<SpriteComponent>();
            while (sprites.MoveNext(out var uid, out var sprite))
                _sprites.RemoveLayer((uid, sprite), LayerKey, false);
        }
        foreach (var atlas in _atlases.Values)
            atlas.Texture.Dispose();
        _atlases.Clear();
        _liveRsi.Clear();
        _nextSweep = TimeSpan.Zero;
    }

    public override void Shutdown()
    {
        _assets.CacheCleared -= Clear;
        _assets.PixelsReceived -= OnPixels;
        Clear();
        base.Shutdown();
    }
}
