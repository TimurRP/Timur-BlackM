using Robust.Shared.GameStates;

namespace Content.Shared._BlackM.Events.Lighting;

[RegisterComponent, NetworkedComponent]
public sealed partial class EmergencyLightingFixtureComponent : Component
{
    public static readonly Color Tint = Color.FromHex("#D92323");
    public const float EnergyLimit = 0.25f;

    [ViewVariables]
    public EntityUid Rule;

    [ViewVariables]
    public Color NativeColor;

    [ViewVariables]
    public float NativeEnergy;

    [ViewVariables]
    public float AppliedEnergy;

    public EntityUid? LastLitBulb;

    public Color GetUnderlyingColor(Color current)
    {
        return current == Tint ? NativeColor : current;
    }

    public float GetUnderlyingEnergy(float current)
    {
        return MathHelper.CloseToPercent(current, AppliedEnergy) ? NativeEnergy : current;
    }
}
