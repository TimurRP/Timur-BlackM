using System.Numerics;
using Content.Client._BlackM.WelcomeMessage;
using Content.Shared._BlackM.Radio;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Radio;

public sealed class DepartmentRadioPortraitControl : Control
{
    private static readonly Vector2i CropOrigin = new(7, 0);
    private static readonly Vector2i CropSize = new(18, 12);
    private static readonly Vector2 IconSize = new(36, 24);
    private readonly List<(Texture Texture, Color Color)> _layers = new();
    private readonly IEntityManager _entities;
    private readonly EntityUid? _source;
    private readonly SpriteView? _live;

    public DepartmentRadioPortraitControl(DepartmentRadioLine line)
    {
        _entities = IoCManager.Resolve<IEntityManager>();
        var sprites = _entities.System<SpriteSystem>();
        var prototypes = IoCManager.Resolve<IPrototypeManager>();

        Name = "RadioPortrait";
        SetSize = IconSize;
        MinSize = IconSize;
        MaxSize = IconSize;
        VerticalAlignment = VAlignment.Top;
        MouseFilter = MouseFilterMode.Ignore;
        RectClipContent = true;

        var portrait = line.Portrait;
        var head = portrait?.Sex == Sex.Female ? "head_f" : "head_m";
        AddLayer(new SpriteSpecifier.Rsi(new("/Textures/Mobs/Species/Human/parts.rsi"), head),
            portrait?.Skin ?? Color.FromHex("#9199A4"));
        if (portrait != null)
        {
            AddLayer(new SpriteSpecifier.Rsi(new("/Textures/Mobs/Customization/eyes.rsi"), "eyes"), portrait.Eyes);
            AddMarking(portrait.Hair, portrait.HairColor);
            AddMarking(portrait.FacialHair, portrait.FacialHairColor);
        }

        if (line.Source is { } net && _entities.TryGetEntity(net, out var uid) &&
            _entities.HasComponent<HumanoidProfileComponent>(uid) && _entities.HasComponent<SpriteComponent>(uid))
        {
            _source = uid;
            _live = new SpriteView(uid, _entities)
            {
                OverrideDirection = Direction.South,
                Scale = new Vector2(2),
                Stretch = SpriteView.StretchMode.None,
                MouseFilter = MouseFilterMode.Ignore,
                Visible = CanShowLive(),
            };
            AddChild(_live);
        }

        void AddLayer(SpriteSpecifier.Rsi spec, Color tint)
        {
            var frame = sprites.Frame0(spec);
            _layers.Add((WelcomeMessageSystem.CropPortrait(frame, CropOrigin, CropSize), tint));
        }

        void AddMarking(string? id, Color tint)
        {
            if (id == null || !prototypes.TryIndex<MarkingPrototype>(id, out var marking))
                return;

            foreach (var layer in marking.Sprites)
                AddLayer(layer.Sprite, tint);
        }
    }

    private bool CanShowLive()
    {
        return _source is { } uid && _entities.TryGetComponent(uid, out MetaDataComponent? meta) &&
               !meta.Deleted && (meta.Flags & MetaDataFlags.Detached) == 0;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_live != null)
            _live.Visible = CanShowLive();
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        if (_live is { Visible: true })
            _live.Arrange(UIBox2.FromDimensions(new Vector2(-14, 0), new Vector2(64)));
        return finalSize;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (_live is { Visible: true })
            return;
        foreach (var (texture, tint) in _layers)
            handle.DrawTextureRect(texture, PixelSizeBox, tint);
    }
}
