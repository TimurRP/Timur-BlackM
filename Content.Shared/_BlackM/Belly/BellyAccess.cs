using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Shared._BlackM.Belly;

public static class BellyAccess
{
    public const HumanoidVisualLayers Layer = HumanoidVisualLayers.Overlay;

    public static bool IsBellyMarking(IPrototypeManager prototypes, ProtoId<MarkingPrototype> marking)
    {
        foreach (var size in prototypes.EnumeratePrototypes<BellySizePrototype>())
        {
            if (size.Marking == marking)
                return true;
        }

        return false;
    }

    public static bool HasBelly(IPrototypeManager prototypes, HumanoidCharacterAppearance appearance)
    {
        foreach (var layers in appearance.Markings.Values)
        {
            if (!layers.TryGetValue(Layer, out var list))
                continue;

            foreach (var marking in list)
            {
                if (IsBellyMarking(prototypes, marking.MarkingId))
                    return true;
            }
        }

        return false;
    }
}

public abstract class SharedBellyAccessSystem : EntitySystem
{
    public abstract bool HasAccess(ICommonSession session);
}
