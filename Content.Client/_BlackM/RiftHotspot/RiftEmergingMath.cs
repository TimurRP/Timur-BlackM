using System.Numerics;
using Content.Shared._BlackM.RiftHotspot;
using Robust.Shared.Maths;

namespace Content.Client._BlackM.RiftHotspot;

public static class RiftEmergingMath
{
    public static float Flight(RiftEmergingComponent comp, TimeSpan now)
    {
        if (comp.FlightDuration <= TimeSpan.Zero)
            return 1f;

        return Math.Clamp((float) ((now - comp.Start) / comp.FlightDuration), 0f, 1f);
    }

    public static float Landing(RiftEmergingComponent comp, TimeSpan now)
    {
        if (comp.LandDuration <= TimeSpan.Zero)
            return 1f;

        return Math.Clamp((float) ((now - comp.Start - comp.FlightDuration) / comp.LandDuration), 0f, 1f);
    }

    public static Vector2 Position(RiftEmergingComponent comp, Vector2 landing, float progress, Angle eyeRotation)
    {
        var travel = 1f - MathF.Pow(1f - progress, 3f);
        var up = (-eyeRotation).RotateVec(Vector2.UnitY);
        return Vector2.Lerp(comp.Origin, landing, travel) + up * MathF.Sin(progress * MathF.PI) * comp.ArcHeight;
    }

    public static float Scale(float progress)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        var x = progress - 1f;
        return 0.15f + 0.85f * (1f + c3 * x * x * x + c1 * x * x);
    }

    public static float Smooth(float x)
    {
        x = Math.Clamp(x, 0f, 1f);
        return x * x * (3f - 2f * x);
    }
}
