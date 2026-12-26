using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._BlackM.Shove;

[RegisterComponent]
public sealed partial class ShoveComponent : Component
{
    [DataField]
    public EntProtoId Action = "ActionShove";

    [DataField]
    public EntityUid? ActionEntity;

    [DataField]
    public ShoveStyle Style = ShoveStyle.Random;

    [DataField]
    public float Distance = 4f;

    [DataField]
    public float Speed = 9f;

    [DataField]
    public bool Pull;

    [DataField]
    public float Spread;

    [DataField]
    public float AreaRadius;

    [DataField]
    public TimeSpan Knockdown = TimeSpan.FromSeconds(2);

    [DataField]
    public TimeSpan KnockdownDelay = TimeSpan.FromSeconds(0.75);

    [DataField]
    public bool DropItems = true;

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(1);

    [DataField]
    public float Intensity = 1f;

    [DataField]
    public float Squash = 1f;

    [DataField]
    public float HopHeight = 0.6f;

    [DataField]
    public int Spins = 2;

    [DataField]
    public float AnimationLength = 1.1f;

    [DataField]
    public bool Lunge = true;

    [DataField]
    public float CameraKick = 1f;

    [DataField]
    public SoundSpecifier? Sound = new SoundPathSpecifier("/Audio/Misc/boing.ogg");

    [DataField]
    public SoundSpecifier? HitSound = new SoundCollectionSpecifier("BoxingHit");

    [DataField]
    public float SoundVariation = 0.15f;

    [DataField]
    public bool Popup = true;

    [DataField]
    public List<LocId> Messages = new()
    {
        "shove-popup-1",
        "shove-popup-2",
        "shove-popup-3",
        "shove-popup-4",
        "shove-popup-5",
        "shove-popup-6",
    };
}
