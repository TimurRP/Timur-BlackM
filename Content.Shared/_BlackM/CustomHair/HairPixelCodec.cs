using Robust.Shared.Maths;

namespace Content.Shared._BlackM.CustomHair;

public static class HairPixelCodec
{
    public const int Size = 32;
    public const int Directions = 4;
    public const int MaxColors = 15;
    public const int PackedSize = 2048;
    public const int MinLength = 2053;
    public const int MaxLength = 2095;
    public const byte Version = 1;

    public static bool InBounds(int direction, int x, int y)
        => (uint)direction < Directions && (uint)x < Size && (uint)y < Size;

    public static int IndexAt(byte[] pixels, int direction, int x, int y)
    {
        var i = direction * 1024 + y * Size + x;
        var b = pixels[2 + 3 * pixels[1] + i / 2];
        return (i & 1) == 0 ? b >> 4 : b & 15;
    }

    public static Color ColorAt(byte[] pixels, int direction, int x, int y)
    {
        var index = IndexAt(pixels, direction, x, y);
        if (index == 0)
            return Color.Transparent;
        var i = 2 + (index - 1) * 3;
        return new Color(pixels[i], pixels[i + 1], pixels[i + 2], (byte)255);
    }

    public static byte[] Encode(byte[] rgb, byte[] indices)
    {
        if (rgb.Length is < 3 or > 45 || rgb.Length % 3 != 0 || indices.Length != 4096)
            throw new ArgumentException("Invalid hair frame or palette length.");
        var count = rgb.Length / 3;
        var pixels = new byte[2 + rgb.Length + PackedSize];
        pixels[0] = Version;
        pixels[1] = (byte) count;
        rgb.CopyTo(pixels, 2);
        for (var i = 0; i < indices.Length; i += 2)
        {
            if (indices[i] > count || indices[i + 1] > count)
                throw new ArgumentException("Invalid hair palette index.");
            pixels[2 + rgb.Length + i / 2] = (byte)((indices[i] << 4) | indices[i + 1]);
        }
        return pixels;
    }

    public static bool TryCanonicalize(byte[] source, out byte[] canonical)
    {
        canonical = Array.Empty<byte>();
        if (source.Length is < MinLength or > MaxLength || source[0] != Version)
            return false;
        var count = source[1];
        if (count is 0 or > MaxColors || source.Length != 2 + 3 * count + PackedSize)
            return false;
        var remap = new byte[MaxColors + 1];
        var colors = new int[MaxColors];

        var used = 0;
        var offset = 2 + count * 3;
        for (var i = 0; i < 4096; i++)
        {
            var packed = source[offset + i / 2];
            var index = (i & 1) == 0 ? packed >> 4 : packed & 15;
            if (index == 0)
                continue;
            if (index > count)
                return false;
            if (remap[index] != 0)
                continue;
            var p = 2 + (index - 1) * 3;
            var color = source[p] << 16 | source[p + 1] << 8 | source[p + 2];
            var slot = Array.IndexOf(colors, color, 0, used);
            if (slot < 0)
            {
                slot = used++;
                colors[slot] = color;
            }
            remap[index] = (byte)(slot + 1);
        }
        if (used == 0)
            return false;
        canonical = new byte[2 + 3 * used + PackedSize];
        canonical[0] = Version;
        canonical[1] = (byte) used;
        for (var i = 0; i < used; i++)
        {
            var p = 2 + 3 * i;
            canonical[p] = (byte)(colors[i] >> 16);
            canonical[p + 1] = (byte)(colors[i] >> 8);
            canonical[p + 2] = (byte)colors[i];
        }
        for (var i = 0; i < PackedSize; i++)
        {
            var b = source[offset + i];
            canonical[2 + 3 * used + i] = (byte)(remap[b >> 4] << 4 | remap[b & 15]);
        }
        return true;
    }
}
