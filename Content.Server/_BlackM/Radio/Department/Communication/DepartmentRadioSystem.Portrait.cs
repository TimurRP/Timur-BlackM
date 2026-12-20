using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared._BlackM.Radio;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Inventory;

namespace Content.Server._BlackM.Radio;

public sealed partial class DepartmentRadioSystem
{
    [Dependency] private SharedVisualBodySystem _visualBody = default!;
    [Dependency] private InventorySystem _inventory = default!;

    private static readonly HashSet<HumanoidVisualLayers> PortraitLayers =
        [HumanoidVisualLayers.Hair, HumanoidVisualLayers.FacialHair];

    private bool HasObscuringFacewear(EntityUid sender)
    {
        const SlotFlags faceSlots = SlotFlags.MASK | SlotFlags.HEAD | SlotFlags.EYES | SlotFlags.OUTERCLOTHING;
        if (!_inventory.TryGetContainerSlotEnumerator(sender, out var items, faceSlots))
            return false;

        while (items.NextItem(out var item))
        {
            if (TryComp<IdentityBlockerComponent>(item, out var blocker) && blocker.Enabled &&
                blocker.Coverage != IdentityBlockerCoverage.NONE)
                return true;
        }
        return false;
    }

    private DepartmentRadioPortrait? CapturePortrait(EntityUid sender)
    {
        if (!TryComp<HumanoidProfileComponent>(sender, out var human) || human.Species != Content.Shared.Preferences.HumanoidCharacterProfile.DefaultSpecies ||
            !_visualBody.TryGatherMarkingsData(sender, PortraitLayers, out var profiles, out _, out var applied) ||
            !profiles.TryGetValue("Head", out var head))
            return null;

        var portrait = new DepartmentRadioPortrait
        {
            Sex = head.Sex,
            Skin = head.SkinColor,
            Eyes = profiles.TryGetValue("Eyes", out var eyes) ? eyes.EyeColor : head.EyeColor,
        };
        if (!applied.TryGetValue("Head", out var layers))
            return portrait;

        if (First(layers, HumanoidVisualLayers.Hair) is { } hair)
        {
            portrait.Hair = hair.MarkingId.Id;
            portrait.HairColor = hair.MarkingColors.Count == 0 ? Color.White : hair.MarkingColors[0];
        }
        if (First(layers, HumanoidVisualLayers.FacialHair) is { } facial)
        {
            portrait.FacialHair = facial.MarkingId.Id;
            portrait.FacialHairColor = facial.MarkingColors.Count == 0 ? Color.White : facial.MarkingColors[0];
        }
        return portrait;
    }

    private static Marking? First(Dictionary<HumanoidVisualLayers, List<Marking>> layers, HumanoidVisualLayers layer)
    {
        return layers.TryGetValue(layer, out var values) && values.Count > 0 ? values[0] : null;
    }
}