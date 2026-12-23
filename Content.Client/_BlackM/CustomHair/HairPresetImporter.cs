using System.IO;
using System.Linq;
using Content.Shared._BlackM.CustomHair;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.Utility;
using Robust.Shared.Maths;
using Robust.Shared.Utility;
using SixLabors.ImageSharp.PixelFormats;
using Image = SixLabors.ImageSharp.Image;

namespace Content.Client._BlackM.CustomHair;

public static class HairPresetImporter
{
    private const int Size = HairPixelCodec.Size;
    private const int Frame = Size * Size;
    private static readonly ResPath HumanRsi = new("Mobs/Customization/human_hair.rsi");
    private static readonly ResPath Texture = new("/Textures/Mobs/Customization/human_hair.rsi");

    public static bool CanImport(MarkingPrototype preset)
    {
        return !preset.Abstract && preset.BodyPart == HumanoidVisualLayers.Hair &&
               preset.Sprites.Count != 0 && preset.Sprites.All(l => l.Sprite.RsiPath == HumanRsi);
    }

    public static bool TryImport(IResourceCache cache, MarkingPrototype preset, HumanoidCharacterProfile profile,
        out HairDraft draft)
    {
        draft = new HairDraft();
        if (profile.Species != "Human" || !CanImport(preset) || !cache.TryGetResource<RSIResource>(Texture, out var resource))
            return false;

        var rsi = resource.RSI;
        if (rsi.Size.X != Size || rsi.Size.Y != Size)
            return false;

        var colors = LayerColors(profile, preset);
        var composite = new Rgba32[Frame * HairPixelCodec.Directions];
        try
        {
            if (cache.ContentFileExists(Texture / "meta.json"))
            {
                for (var layer = 0; layer < preset.Sprites.Count; layer++)
                {
                    var name = preset.Sprites[layer].Sprite.RsiState;
                    if (!rsi.TryGetState(name, out var state) || state.IsAnimated ||
                        !cache.TryContentFileRead(Texture / (name + ".png"), out var stream))
                        return false;

                    using (stream)
                    using (var image = Image.Load<Rgba32>(stream))
                    {
                        var columns = image.Width / Size;
                        if (columns <= 0 || image.Width % Size != 0 || image.Height % Size != 0)
                            return false;
                        var pixels = image.GetPixelSpan();
                        for (var dir = 0; dir < HairPixelCodec.Directions; dir++)
                        {
                            var tile = state.Icons.Length == 1 ? 0 : dir;
                            if (!Composite(pixels, image.Width, image.Height, tile % columns * Size, tile / columns * Size,
                                    dir, colors[layer], composite))
                                return false;
                        }
                    }
                }
            }
            else
            {
                if (!cache.TryContentFileRead(Texture.WithExtension("rsic"), out var stream))
                    return false;

                using (stream)
                using (var sheet = Image.Load<Rgba32>(stream))
                {
                    var originX = int.MaxValue;
                    var originY = int.MaxValue;
                    foreach (var state in rsi)
                    {
                        var first = state.Icons[0][0].SubRegion;
                        originX = Math.Min(originX, (int)first.Left);
                        originY = Math.Min(originY, (int)first.Top);
                    }

                    var pixels = sheet.GetPixelSpan();
                    for (var layer = 0; layer < preset.Sprites.Count; layer++)
                    {
                        if (!rsi.TryGetState(preset.Sprites[layer].Sprite.RsiState, out var state))
                            return false;
                        for (var dir = 0; dir < HairPixelCodec.Directions; dir++)
                        {
                            var rect = state.Icons[state.Icons.Length == 1 ? 0 : dir][0].SubRegion;
                            if (!Composite(pixels, sheet.Width, sheet.Height,
                                    (int)rect.Left - originX, (int)rect.Top - originY, dir, colors[layer], composite))
                                return false;
                        }
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException)
        {
            return false;
        }

        return Quantize(composite, out draft);
    }

    private static List<Color> LayerColors(HumanoidCharacterProfile profile, MarkingPrototype preset)
    {
        var selected = new List<Marking>();
        foreach (var layers in profile.Appearance.Markings.Values)
        {
            if (layers.TryGetValue(HumanoidVisualLayers.Hair, out var hair))
                selected.AddRange(hair);
        }
        var defaults = MarkingColoring.GetMarkingLayerColors(preset, profile.Appearance.SkinColor,
            profile.Appearance.EyeColor, selected);

        IReadOnlyList<Color>? current = null;
        IReadOnlyList<Color>? exact = null;
        foreach (var marking in selected)
        {
            if (marking.MarkingColors.Count == 0)
                continue;
            current ??= marking.MarkingColors;
            if (marking.MarkingId.Id == preset.ID)
            {
                exact = marking.MarkingColors;
                break;
            }
        }
        for (var i = 0; i < defaults.Count; i++)
        {
            if (exact != null && i < exact.Count)
                defaults[i] = exact[i];
            else if (current != null && preset.Sprites[i].Coloring == null && !preset.Sprites[i].ForcedColoring)
                defaults[i] = current[Math.Min(i, current.Count - 1)];
        }
        return defaults;
    }

    private static bool Composite(ReadOnlySpan<Rgba32> source, int width, int height, int left, int top,
        int direction, Color tint, Rgba32[] composite)
    {
        if (left < 0 || top < 0 || left + Size > width || top + Size > height)
            return false;
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            var raw = source[(top + y) * width + left + x];
            var alpha = Multiply(raw.A, tint.AByte);
            if (alpha == 0)
                continue;
            var i = direction * Frame + y * Size + x;
            var dst = composite[i];
            var remain = Multiply(dst.A, 255 - alpha);
            var total = alpha + remain;
            composite[i] = new Rgba32(
                (byte)((Multiply(raw.R, tint.RByte) * alpha + dst.R * remain + total / 2) / total),
                (byte)((Multiply(raw.G, tint.GByte) * alpha + dst.G * remain + total / 2) / total),
                (byte)((Multiply(raw.B, tint.BByte) * alpha + dst.B * remain + total / 2) / total),
                (byte)total);
        }
        return true;
    }

    private static int Multiply(int a, int b) => (a * b + 127) / 255;

    private static bool Quantize(Rgba32[] composite, out HairDraft draft)
    {
        draft = new HairDraft();
        var counts = new Dictionary<int, int>();
        for (var i = 0; i < composite.Length; i++)
        {
            if (composite[i].A < 128)
                continue;
            var key = Key(composite[i]);
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }
        if (counts.Count == 0)
            return false;

        var samples = counts.Keys.OrderByDescending(c => counts[c]).ThenBy(c => c).ToArray();
        var palette = new List<int> { samples[0] };
        var distances = new int[samples.Length];
        Array.Fill(distances, int.MaxValue);
        while (palette.Count < Math.Min(HairPixelCodec.MaxColors, samples.Length))
        {
            long best = -1;
            var chosen = 0;
            for (var j = 0; j < samples.Length; j++)
            {
                var key = samples[j];
                distances[j] = Math.Min(distances[j], Distance(key, palette[^1]));
                var score = (long)distances[j] * counts[key];
                if (score <= best)
                    continue;
                best = score;
                chosen = key;
            }
            palette.Add(chosen);
        }

        var rgb = new byte[palette.Count * 3];
        for (var p = 0; p < palette.Count; p++)
        {
            rgb[p * 3] = (byte)(palette[p] >> 16);
            rgb[p * 3 + 1] = (byte)(palette[p] >> 8);
            rgb[p * 3 + 2] = (byte)palette[p];
        }
        var map = new Dictionary<int, byte>();
        foreach (var sample in samples)
        {
            var best = int.MaxValue;
            for (var j = 0; j < palette.Count; j++)
            {
                var distance = Distance(sample, palette[j]);
                if (distance >= best)
                    continue;
                best = distance;
                map[sample] = (byte)(j + 1);
            }
        }
        var indices = new byte[composite.Length];
        for (var i = 0; i < indices.Length; i++)
        {
            if (composite[i].A >= 128)
                indices[i] = map[Key(composite[i])];
        }
        draft = HairDraft.FromPayload(HairPixelCodec.Encode(rgb, indices));
        return true;
    }

    private static int Key(Rgba32 c) => c.R << 16 | c.G << 8 | c.B;

    private static int Distance(int a, int b)
    {
        var r = (a >> 16) - (b >> 16);
        var g = ((a >> 8) & 255) - ((b >> 8) & 255);
        var blue = (a & 255) - (b & 255);
        return 3 * r * r + 6 * g * g + 2 * blue * blue;
    }
}

