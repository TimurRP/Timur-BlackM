using System.Numerics;
using Content.Shared._BlackM.Shove;

namespace Content.Client._BlackM.Shove;

public readonly record struct ShovePose(
    float Along,
    float Across,
    float ScaleX,
    float ScaleY,
    float Rotation,
    Vector2 Offset)
{
    public Matrix3x2 ToMatrix(float angle)
    {
        var along = MathF.Max(Along, 0.05f);
        var across = MathF.Max(Across, 0.05f);
        var scaleX = MathF.Max(ScaleX, 0.05f);
        var scaleY = MathF.Max(ScaleY, 0.05f);

        return Matrix3x2.CreateRotation(Rotation) *
               Matrix3x2.CreateRotation(-angle) *
               Matrix3x2.CreateScale(along, across) *
               Matrix3x2.CreateRotation(angle) *
               Matrix3x2.CreateScale(scaleX, scaleY);
    }
}

public static class ShovePoses
{
    private const float FeetAnchor = 0.5f;

    public static ShovePose Evaluate(ShoveStyle style, float t, ShovePlayback p)
    {
        return style switch
        {
            ShoveStyle.Yeet => Yeet(t, p),
            ShoveStyle.Pancake => Pancake(t, p),
            ShoveStyle.Spin => Spin(t, p),
            ShoveStyle.Jelly => Jelly(t, p),
            _ => Boop(t, p),
        };
    }

    public static ShovePose Boop(float t, ShovePlayback p)
    {
        var k = p.Intensity;
        var q = p.Squash * k;
        var amount = t < 0.08f ? Smooth(t / 0.08f) : Spring((t - 0.08f) / 0.92f, 3f, 5f);
        var rotation = p.Side * 0.5f * k * Decay(t, 4f) * MathF.Sin(MathF.Tau * 2.5f * t);
        var hop = p.HopHeight * 0.35f * Arc(t, 0.05f, 0.45f);

        return new ShovePose(1f - 0.38f * q * amount,
            1f + 0.28f * q * amount,
            1f,
            1f,
            rotation,
            new Vector2(0f, hop));
    }

    public static ShovePose Yeet(float t, ShovePlayback p)
    {
        var k = p.Intensity;
        var q = p.Squash * k;
        const float windup = 0.12f;
        const float landing = 0.72f;

        if (t < windup)
        {
            var u = Smooth(t / windup);
            return new ShovePose(1f - 0.3f * q * u, 1f + 0.22f * q * u, 1f, 1f, -p.Side * 0.25f * k * u, Vector2.Zero);
        }

        if (t < landing)
        {
            var u = (t - windup) / (landing - windup);
            var stretch = 1f - Smooth(u);
            var lean = -p.Side * 0.25f * k * (1f - Smooth(MathF.Min(u * 4f, 1f)));
            var spin = p.Side * MathF.Tau * p.Spins * EaseOutCubic(u);
            var hop = p.HopHeight * 4f * u * (1f - u);
            return new ShovePose(1f + 0.5f * q * stretch, 1f - 0.25f * q * stretch, 1f, 1f, lean + spin, new Vector2(0f, hop));
        }

        var l = (t - landing) / (1f - landing);
        var s = Spring(l, 2.5f, 4f);
        var scaleY = 1f - 0.45f * q * s;
        var wobble = p.Side * 0.12f * k * Decay(l, 4f) * MathF.Sin(MathF.Tau * 2f * l);
        return new ShovePose(1f, 1f, 1f + 0.32f * q * s, scaleY, wobble, new Vector2(0f, (scaleY - 1f) * FeetAnchor));
    }

    public static ShovePose Pancake(float t, ShovePlayback p)
    {
        var k = p.Intensity;
        var q = p.Squash * k;
        var flat = Math.Clamp(1f - 0.78f * q, 0.12f, 1f);
        var wide = 1f + 0.6f * q;
        const float smash = 0.07f;
        const float release = 0.6f;

        float scaleX;
        float scaleY;
        var rotation = 0f;
        var hop = 0f;

        if (t < smash)
        {
            var u = EaseOutCubic(t / smash);
            scaleX = Lerp(1f, wide, u);
            scaleY = Lerp(1f, flat, u);
        }
        else if (t < release)
        {
            var tremble = 0.03f * k * MathF.Sin(t * 70f);
            scaleX = wide - tremble;
            scaleY = flat + tremble;
        }
        else
        {
            var u = (t - release) / (1f - release);
            var s = Spring(u, 3f, 3.5f);
            scaleX = 1f + (wide - 1f) * s;
            scaleY = 1f + (flat - 1f) * s;
            hop = p.HopHeight * 0.5f * Arc(u, 0f, 0.45f);
            rotation = p.Side * 0.15f * k * Decay(u, 3f) * MathF.Sin(MathF.Tau * 3f * u);
        }

        return new ShovePose(1f, 1f, scaleX, scaleY, rotation, new Vector2(0f, (scaleY - 1f) * FeetAnchor + hop));
    }

    public static ShovePose Spin(float t, ShovePlayback p)
    {
        var k = p.Intensity;
        var q = p.Squash * k;
        var turns = Math.Max(p.Spins, 1);
        var rotation = p.Side * MathF.Tau * turns * EaseOutCubic(t);
        var pulse = 0.12f * q * MathF.Sin(MathF.Tau * turns * 2f * t) * (1f - t);
        var sway = 0.06f * k * MathF.Sin(MathF.Tau * 6f * t) * (1f - t);
        var hop = p.HopHeight * 0.3f * Arc(t, 0f, 0.5f);

        return new ShovePose(1f, 1f, 1f + pulse, 1f - pulse, rotation, new Vector2(sway, hop));
    }

    public static ShovePose Jelly(float t, ShovePlayback p)
    {
        var k = p.Intensity;
        var q = p.Squash * k;
        var w = Spring(t, 4f, 3.5f);
        var scaleY = 1f - 0.35f * q * w;
        var rotation = p.Side * 0.25f * k * Decay(t, 3f) * MathF.Sin(MathF.Tau * 3f * t);

        return new ShovePose(1f, 1f, 1f + 0.35f * q * w, scaleY, rotation, new Vector2(0f, (scaleY - 1f) * FeetAnchor));
    }

    public static ShovePose Lunge(float t, ShovePlayback p)
    {
        float reach;
        if (t < 0.25f)
            reach = -0.1f * Smooth(t / 0.25f);
        else if (t < 0.45f)
            reach = Lerp(-0.1f, 0.32f, Smooth((t - 0.25f) / 0.2f));
        else
            reach = 0.32f * (1f - EaseOutCubic((t - 0.45f) / 0.55f));

        reach *= p.Intensity;
        var along = reach > 0f ? 1f + 0.6f * reach : 1f + 1.2f * reach;
        var across = reach > 0f ? 1f - 0.3f * reach : 1f - 0.6f * reach;

        return new ShovePose(along, across, 1f, 1f, 0f, p.Direction * reach);
    }

    private static float Spring(float t, float frequency, float damping)
    {
        return MathF.Exp(-damping * t) * MathF.Cos(MathF.Tau * frequency * t);
    }

    private static float Decay(float t, float damping)
    {
        return MathF.Exp(-damping * t);
    }

    private static float Arc(float t, float from, float to)
    {
        if (t <= from || t >= to)
            return 0f;

        var u = (t - from) / (to - from);
        return 4f * u * (1f - u);
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static float EaseOutCubic(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        var inv = 1f - t;
        return 1f - inv * inv * inv;
    }

    private static float Lerp(float a, float b, float t)
    {
        return a + (b - a) * t;
    }
}
