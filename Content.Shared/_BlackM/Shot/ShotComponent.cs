namespace Content.Shared._BlackM.Shot;

[RegisterComponent]
public sealed partial class ShotComponent : Component
{
    [DataField] public string Style = "fire";

    [DataField] public bool Impact = true;
    [DataField] public float ImpactScale = 1f;
    [DataField] public bool Light = true;

    [DataField] public bool Smoke = true;
    [DataField] public float SmokeScale = 1f;
    [DataField] public float SmokeAlpha = 0.6f;
    [DataField] public Color SmokeColor = Color.FromHex("#c4c4c9");

    [DataField] public bool ProjectileSmoke;
}
