namespace Content.Server._BlackM.Underground;

public static class UndergroundLocator
{
    public static TimeSpan GetInterval(float distance)
    {
        var clamped = Math.Clamp(distance, 0f, 30f);
        return TimeSpan.FromSeconds(0.35 + clamped * (2.15 / 30.0));
    }
}
