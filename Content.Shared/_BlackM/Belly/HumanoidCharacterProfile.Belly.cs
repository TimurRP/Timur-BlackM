using Content.Shared._BlackM.Belly;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    private void EnsureBellyAccess(ICommonSession session, IDependencyCollection collection)
    {
        var prototypes = collection.Resolve<IPrototypeManager>();
        if (!BellyAccess.HasBelly(prototypes, Appearance))
            return;

        if (!collection.Resolve<IEntitySystemManager>().TryGetEntitySystem<SharedBellyAccessSystem>(out var access))
            return;

        if (access.HasAccess(session))
            return;

        Appearance = Appearance.WithMarkings(WithoutBelly(prototypes, Appearance.Markings));
    }

    public static Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> WithoutBelly(
        IPrototypeManager prototypes,
        Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> markings)
    {
        var result = new Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>();
        foreach (var (organ, layers) in markings)
        {
            var copy = new Dictionary<HumanoidVisualLayers, List<Marking>>();
            foreach (var (layer, list) in layers)
            {
                copy[layer] = layer == BellyAccess.Layer
                    ? list.FindAll(m => !BellyAccess.IsBellyMarking(prototypes, m.MarkingId))
                    : new List<Marking>(list);
            }

            result[organ] = copy;
        }

        return result;
    }
}
