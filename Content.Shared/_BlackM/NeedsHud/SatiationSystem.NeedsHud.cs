using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared.Nutrition.EntitySystems;

public abstract partial class SatiationSystem
{
    public bool TryGetNeedsHudValues(EntityUid uid, ProtoId<SatiationTypePrototype> type,
        out float current, out float maximum, out float warning, out float consequence)
    {
        current = maximum = warning = consequence = 0f;
        if ((type != Hunger && type != Thirst) ||
            !TryComp<SatiationComponent>(uid, out var component) ||
            GetAndResolveSatiationOfType(component, type) is not var (satiation, proto) ||
            !proto.Thresholds.TryGetValue(type == Hunger ? "Peckish" : "Thirsty", out var warn) ||
            !proto.Thresholds.TryGetValue(type == Hunger ? "Starving" : "Parched", out var critical) ||
            proto.MaximumValue <= 0 || warn <= critical)
            return false;

        current = CalculateCurrentValue(satiation, proto);
        maximum = proto.MaximumValue;
        warning = warn;
        consequence = critical;
        return true;
    }
}
