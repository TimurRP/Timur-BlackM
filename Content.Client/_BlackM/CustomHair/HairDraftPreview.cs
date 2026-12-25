using System.Numerics;
using Content.Client._BlackM.Lobby.Terminal;
using Content.Shared._BlackM.CustomHair;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._BlackM.CustomHair;

public sealed partial class HairDraftPreview : BoxContainer
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IDependencyCollection _dependencies = default!;

    private static readonly Direction[] Directions = { Direction.South, Direction.North, Direction.East, Direction.West };
    private static readonly string[] Names = { "custom-hair-south", "custom-hair-north", "custom-hair-east", "custom-hair-west" };
    private readonly SpriteView[] _views = new SpriteView[4];
    private readonly Rgba32[][] _pixels = new Rgba32[4][];
    private readonly Rgba32[] _palette = new Rgba32[16];
    private HairDraft? _draft;
    private HumanoidCharacterProfile? _profile;
    private EntityUid? _dummy;
    private OwnedTexture? _texture;
    private RSI.State? _state;
    private bool _pending;
    private int _lastVersion = -1;

    public HairDraftPreview()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 2;
        BoxContainer? row = null;
        for (var d = 0; d < Directions.Length; d++)
        {
            _pixels[d] = new Rgba32[HairPixelCodec.Size * HairPixelCodec.Size];
            if (d % 2 == 0)
            {
                row = new BoxContainer { HorizontalExpand = true, VerticalExpand = true, SeparationOverride = 6 };
                AddChild(row);
            }

            var column = new BoxContainer
            {
                Orientation = LayoutOrientation.Vertical, HorizontalExpand = true,
                VerticalExpand = true, SeparationOverride = 0,
            };
            var view = new SpriteView
            {
                OverrideDirection = Directions[d], Scale = new Vector2(1.75f),
                Stretch = SpriteView.StretchMode.Fit, MinHeight = 48, VerticalExpand = true, HorizontalExpand = true,
            };
            var label = new Label { Text = Loc.GetString(Names[d]), FontColorOverride = LobbyPalette.Muted, HorizontalAlignment = HAlignment.Center };
            column.AddChild(view);
            column.AddChild(label);
            row!.AddChild(column);
            _views[d] = view;
        }
    }

    public void Bind(HairDraft draft, HumanoidCharacterProfile profile)
    {
        Release();
        _draft = draft;
        _profile = profile;
        if (IsInsideTree)
            CreateScene();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        CreateScene();
    }

    private void CreateScene()
    {
        if (_dummy != null || _draft == null || _profile is not { } profile || profile.Species != "Human")
            return;
        var preview = profile.WithCustomHairStyle((Guid?) null);
        var appearance = new HumanoidCharacterAppearance(preview.Appearance);
        if (appearance.Markings.TryGetValue("Head", out var headLayers))
        {
            var localHead = new Dictionary<HumanoidVisualLayers, List<Marking>>(headLayers);
            localHead.Remove(HumanoidVisualLayers.Hair);
            appearance.Markings["Head"] = localHead;
        }
        preview = preview.WithCharacterAppearance(appearance);
        _dummy = _entities.SpawnEntity("AppearanceHuman", MapCoordinates.Nullspace);
        _entities.System<SharedVisualBodySystem>().ApplyProfileTo(_dummy.Value, preview);
        var sprites = _entities.System<SpriteSystem>();
        if (!sprites.LayerMapTryGet(_dummy.Value, HumanoidVisualLayers.Hair, out var anchor, false))
            return;
        var (rsi, sheet) = CustomHairRenderSystem.CreateSheet(_dependencies);
        _texture = sheet;
        _state = rsi["directions"];
        Upload(force: true);
        sprites.AddRsiLayer(_dummy.Value, "directions", rsi, anchor + 1);
        foreach (var view in _views)
            view.SetEntity(_dummy);
        _draft.Changed += InvalidateDraft;
    }

    private void InvalidateDraft() => _pending = _draft != null && _draft.ContentVersion != _lastVersion;

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_pending)
            Upload(force: false);
    }

    private void Upload(bool force)
    {
        _pending = false;
        if (_draft == null || _texture == null || _state == null)
            return;
        _lastVersion = _draft.ContentVersion;
        const int size = HairPixelCodec.Size;
        for (var index = 1; index <= _draft.PaletteCount; index++)
        {
            var c = _draft.GetColor(index);
            _palette[index] = new Rgba32(c.RByte, c.GByte, c.BByte, 255);
        }
        for (var d = 0; d < Directions.Length; d++)
        {
            var frame = _pixels[d];
            var dirty = force;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var i = y * size + x;
                    var color = _palette[_draft.GetPixel(d, x, y)];
                    if (!force && frame[i].Equals(color))
                        continue;
                    frame[i] = color;
                    dirty = true;
                }
            }
            if (dirty)
            {
                var position = (Vector2i) _state.Icons[d][0].SubRegion.TopLeft;
                _texture.SetSubImage(position, (size, size), new ReadOnlySpan<Rgba32>(frame));
            }
        }
    }

    private void Release()
    {
        if (_draft != null)
            _draft.Changed -= InvalidateDraft;
        foreach (var view in _views)
            view.SetEntity((EntityUid?) null);
        if (_dummy is { } dummy && _entities.EntityExists(dummy))
            _entities.DeleteEntity(dummy);
        _dummy = null;
        _state = null;
        _texture?.Dispose();
        _texture = null;
        _pending = false;
    }

    protected override void ExitedTree()
    {
        Release();
        base.ExitedTree();
    }
}
