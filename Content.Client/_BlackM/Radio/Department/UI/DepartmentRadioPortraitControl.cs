using System.Linq;
using System.Numerics;
using Content.Client.Toggleable;
using Content.Shared._BlackM.Radio;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Radio;

public sealed class DepartmentRadioPortraitControl : Control
{
    private static readonly Vector2 IconSize = new(36, 24);
    private static readonly Vector2 FrameSize = new(20, 13.333334f);
    private static readonly Vector2 FrameOrigin = new(6, 0);
    private static readonly ResPath TextureRoot = new("/Textures");
    private const float PixelsPerMeter = 32f;
    private readonly List<(Texture Texture, DepartmentRadioPortraitLayer Layer)> _draw = new();

    public DepartmentRadioPortraitControl(DepartmentRadioLine line)
    {
        Name = "RadioPortrait";
        SetSize = IconSize;
        MinSize = IconSize;
        MaxSize = IconSize;
        VerticalAlignment = VAlignment.Top;
        MouseFilter = MouseFilterMode.Ignore;
        RectClipContent = true;

        var resources = IoCManager.Resolve<IResourceCache>();
        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        var factory = IoCManager.Resolve<IComponentFactory>();
        var portrait = line.Portrait;
        var layers = new List<(DepartmentRadioPortraitLayer Layer, RSI? DefaultRsi, bool SpeciesVariants)>();
        if (portrait?.ShowFace == true)
        {
            foreach (var layer in portrait.Body)
                layers.Add((layer, null, false));
        }
        else
        {
            layers.Add((new DepartmentRadioPortraitLayer(0, "Mobs/Species/Human/parts.rsi", "head_m", null,
                Color.FromHex("#9199A4"), Vector2.Zero, Vector2.One, Angle.Zero), null, false));
        }

        if (portrait != null)
        {
            foreach (var item in portrait.Equipment)
            {
                EntityPrototype? prototype = null;
                if (item.Prototype is { } id)
                    prototypes.TryIndex(id, out prototype);
                var baseRsi = LoadRsi(item.Rsi);
                if (baseRsi == null && prototype?.TryComp(out SpriteComponent? sprite, factory) == true)
                    baseRsi = sprite.BaseRSI;

                foreach (var layer in item.Layers)
                    layers.Add((layer, baseRsi, true));

                if (!item.Toggled || prototype == null || !prototype.TryComp(out ToggleableVisualsComponent? toggle, factory))
                    continue;

                if (!toggle.ClothingVisuals.TryGetValue($"{item.Slot}-{portrait.Species}", out var visuals) &&
                    !toggle.ClothingVisuals.TryGetValue(item.Slot, out visuals))
                    continue;

                foreach (var layer in visuals.Take(12))
                {
                    if (layer.Visible == false || layer.CopyToShaderParameters != null)
                        continue;
                    var visual = new DepartmentRadioPortraitLayer(item.Order, layer.RsiPath, layer.State, layer.TexturePath,
                        item.ToggleColor ?? layer.Color ?? Color.White, item.Offset + (layer.Offset ?? Vector2.Zero),
                        layer.Scale ?? Vector2.One, layer.Rotation ?? Angle.Zero);
                    layers.Add((visual, baseRsi, true));
                }
            }
        }

        foreach (var (layer, baseRsi, speciesVariants) in layers.OrderBy(layer => layer.Layer.Order))
        {
            if (layer.Texture is { } texturePath)
            {
                if (resources.TryGetResource<TextureResource>(TextureRoot / new ResPath(texturePath), out var texture))
                    _draw.Add((texture.Texture, layer));
                continue;
            }

            var rsi = layer.Rsi == null ? baseRsi : LoadRsi(layer.Rsi) ?? baseRsi;
            if (rsi == null || layer.State is not { } state)
                continue;

            if (speciesVariants && portrait?.Species is { } species && !state.EndsWith(species, StringComparison.Ordinal) &&
                rsi.TryGetState($"{state}-{species}", out var speciesState))
                _draw.Add((speciesState.Frame0, layer));
            else if (rsi.TryGetState(state, out var baseState))
                _draw.Add((baseState.Frame0, layer));
        }

        RSI? LoadRsi(string? path)
        {
            return path != null && resources.TryGetResource<RSIResource>(TextureRoot / new ResPath(path), out var resource)
                ? resource.RSI
                : null;
        }
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var scale = MathF.Min(PixelWidth / FrameSize.X, PixelHeight / FrameSize.Y);
        if (scale <= 0)
            return;

        var center = (new Vector2(16) - FrameOrigin) * scale;
        center += (PixelSize - FrameSize * scale) * 0.5f;
        foreach (var (texture, layer) in _draw)
        {
            var position = center + layer.Offset * new Vector2(1, -1) * (PixelsPerMeter * scale);
            var size = (Vector2) texture.Size * Vector2.Abs(layer.Scale) * scale;
            var oldTransform = handle.GetTransform();
            if (layer.Rotation != Angle.Zero || layer.Scale.X < 0 || layer.Scale.Y < 0)
            {
                var flip = new Vector2(layer.Scale.X < 0 ? -1 : 1, layer.Scale.Y < 0 ? -1 : 1);
                handle.SetTransform(Matrix3x2.CreateScale(flip, position) *
                    Matrix3x2.CreateRotation(-(float) layer.Rotation.Theta, position) * oldTransform);
            }

            handle.DrawTextureRect(texture, UIBox2.FromDimensions(position - size * 0.5f, size), layer.Tint);
            handle.SetTransform(oldTransform);
        }
    }
}
