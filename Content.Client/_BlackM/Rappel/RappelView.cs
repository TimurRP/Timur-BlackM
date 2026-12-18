using System.Numerics;
using Content.Shared._BlackM.Rappel;

namespace Content.Client._BlackM.Rappel;

internal readonly record struct RappelView(Angle CameraRotation, Vector2 ScreenTop)
{
    private const float OffscreenMargin = 1f;
    private const float RopeTopExtra = 4f;
    private const float HarnessHeight = 0.10f;
    private const float RopeTailHeight = -0.35f;

    public Angle Rotation => -CameraRotation;
    public Vector2 Up => Rotation.RotateVec(Vector2.UnitY);

    private float GetStartHeight(Vector2 landing, float height)
    {
        return MathF.Max(height, Vector2.Dot(ScreenTop - landing, Up) + OffscreenMargin);
    }

    public Vector2 GetBodyPosition(Vector2 landing, RappellingComponent rappel, TimeSpan now)
    {
        var progress = SharedRappelSystem.GetProgress(rappel, now);
        var height = GetStartHeight(landing, rappel.Height);
        return landing + Up * (height * (1f - SharedRappelSystem.GetDescentTravel(progress)));
    }

    public (Vector2 Top, Vector2 Tip) GetRopeSpan(Vector2 landing, RappelDeployedRopeComponent rope, TimeSpan now)
    {
        var height = GetStartHeight(landing, rope.Height);
        var progress = rope.DeployDuration <= 0f ? 1f : Math.Clamp(
            (float) (now - rope.DeployStart).TotalSeconds / rope.DeployDuration, 0f, 1f);
        var ease = progress * progress * (3f - 2f * progress);
        var up = Up;
        return (landing + up * (height + RopeTopExtra),
            landing + up * float.Lerp(height + HarnessHeight, RopeTailHeight, ease));
    }
}
