using System.Numerics;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Nutrition.Prototypes;
using Content.Shared.Popups;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._BlackM.Hunger;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class StarvationComponent : Component
{
    [DataField]
    public ProtoId<SatiationTypePrototype> Satiation = "Hunger";

    [DataField]
    public SatiationValue Threshold = "Peckish";

    [DataField]
    public ProtoId<ReagentPrototype> Reagent = "BlackMStarvagen";

    [DataField]
    public FixedPoint2 MaxReagent = 12;

    [DataField]
    public FixedPoint2 ReagentStep = 0.5;

    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(2);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;

    [DataField]
    public Vector2 VignetteAlpha = new(0.75f, 1f);

    [DataField]
    public Vector2 VignetteInnerRadius = new(0.5f, 0.05f);

    [DataField]
    public Vector2 VignetteOuterRadius = new(0.85f, 0.5f);

    [DataField]
    public Color VignetteColor = Color.Black;

    [DataField]
    public List<StarvationPopup> Popups = new()
    {
        new() { Threshold = 90, Message = "starvation-popup-90", Type = PopupType.Medium },
        new() { Threshold = 60, Message = "starvation-popup-60", Type = PopupType.MediumCaution },
        new() { Threshold = 30, Message = "starvation-popup-30", Type = PopupType.LargeCaution },
        new() { Threshold = 0, Message = "starvation-popup-0", Type = PopupType.LargeCaution },
    };

    [ViewVariables]
    public int PopupStage = -1;
}

[DataDefinition]
public sealed partial class StarvationPopup
{
    [DataField(required: true)]
    public float Threshold;

    [DataField(required: true)]
    public LocId Message;

    [DataField]
    public PopupType Type = PopupType.Medium;
}
