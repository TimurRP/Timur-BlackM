using System.Linq;
using System.Numerics;
using Content.Shared._BlackM.Radio;
using Content.Shared.Body;
using Content.Shared.Clothing.Components;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Toggleable;

namespace Content.Server._BlackM.Radio;

public sealed partial class DepartmentRadioSystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedAppearanceSystem _portraitAppearance = default!;

    private const int PortraitLayerLimit = 40;
    private const int PortraitClothingLayerLimit = 12;
    private const SlotFlags PortraitSlots = SlotFlags.HEAD | SlotFlags.EYES | SlotFlags.MASK | SlotFlags.EARS | SlotFlags.OUTERCLOTHING;

    private bool HasObscuringFacewear(EntityUid sender)
    {
        var visibility = new SeeIdentityAttemptEvent();
        RaiseLocalEvent(sender, visibility);
        if (visibility.NameOverride != null)
            return true;

        const SlotFlags face = SlotFlags.MASK | SlotFlags.HEAD | SlotFlags.EYES | SlotFlags.OUTERCLOTHING;
        if (!_inventory.TryGetContainerSlotEnumerator(sender, out var slots, face))
            return false;

        var coverage = IdentityBlockerCoverage.NONE;
        while (slots.NextItem(out var item))
        {
            if (TryComp<IdentityBlockerComponent>(item, out var blocker) && blocker.Enabled)
                coverage |= blocker.Coverage;
        }
        return coverage == IdentityBlockerCoverage.FULL;
    }

    private DepartmentRadioPortrait? CapturePortrait(EntityUid sender, bool showFace = true)
    {
        if (!TryComp<HumanoidProfileComponent>(sender, out var human))
            return null;

        var species = TryComp<InventoryComponent>(sender, out var inventory) && inventory.SpeciesId != null
            ? inventory.SpeciesId
            : human.Species.Id;
        var body = new List<DepartmentRadioPortraitLayer>();
        var equipment = new List<DepartmentRadioPortraitEquipment>();
        if (showFace && _containers.TryGetContainer(sender, BodyComponent.ContainerID, out var organs))
        {
            var hidden = CompOrNull<HideableHumanoidLayersComponent>(sender)?.HiddenLayers;
            foreach (var organ in organs.ContainedEntities)
            {
                if (TryComp<VisualOrganComponent>(organ, out var visual) &&
                    visual.Layer is HumanoidVisualLayers visualLayer && PortraitOrder(visualLayer) is { } order &&
                    hidden?.ContainsKey(visualLayer) != true &&
                    body.Count < PortraitLayerLimit && visual.Data.Visible != false)
                {
                    var color = visual.Data.Color ?? (visualLayer == HumanoidVisualLayers.Eyes
                        ? visual.Profile.EyeColor
                        : visual.Profile.SkinColor);
                    body.Add(Layer(order, visual.Data, color, Vector2.Zero));
                }

                if (!TryComp<VisualOrganMarkingsComponent>(organ, out var markings))
                    continue;

                foreach (var (markingLayer, applied) in markings.Markings)
                {
                    if (PortraitOrder(markingLayer) is not { } markingOrder || hidden?.ContainsKey(markingLayer) == true)
                        continue;

                    foreach (var marking in applied.AsEnumerable().Reverse())
                    {
                        if (!_proto.TryIndex(marking.MarkingId, out MarkingPrototype? prototype))
                            continue;

                        for (var i = 0; i < prototype.Sprites.Count && body.Count < PortraitLayerLimit; i++)
                        {
                            var sprite = prototype.Sprites[i].Sprite;
                            var tint = i < marking.MarkingColors.Count ? marking.MarkingColors[i] : Color.White;
                            body.Add(new DepartmentRadioPortraitLayer(markingOrder + 1, sprite.RsiPath.ToString(),
                                sprite.RsiState, null, tint, Vector2.Zero, Vector2.One, Angle.Zero));
                        }
                    }
                }
            }
        }

        if (_inventory.TryGetContainerSlotEnumerator(sender, out var slots, PortraitSlots))
        {
            while (slots.NextItem(out var item, out var slot))
            {
                if (!TryComp<ClothingComponent>(item, out var clothing) || ClothingOrder(slot.Name) is not { } order)
                    continue;

                var layers = new List<DepartmentRadioPortraitLayer>();
                var rsi = clothing.RsiPath ?? CompOrNull<ItemComponent>(item)?.RsiPath;
                var clothingVisuals = clothing.ClothingVisuals;
                if (!clothingVisuals.TryGetValue($"{slot.Name}-{species}", out var visuals) &&
                    !clothingVisuals.TryGetValue(slot.Name, out visuals))
                {
                    var equipSlot = slot.Name == "head" ? "HELMET" : slot.Name.ToUpperInvariant();
                    var prefix = string.IsNullOrEmpty(clothing.EquippedPrefix) ? string.Empty : clothing.EquippedPrefix + "-";
                    layers.Add(new DepartmentRadioPortraitLayer(order, rsi,
                        clothing.EquippedState ?? $"{prefix}equipped-{equipSlot}", null, Color.White, slot.Offset,
                        clothing.Scale, Angle.Zero));
                }
                else
                {
                    foreach (var visual in visuals)
                    {
                        if (layers.Count == PortraitClothingLayerLimit)
                            break;
                        if (visual.Visible != false && visual.CopyToShaderParameters == null)
                            layers.Add(Layer(order, visual, visual.Color ?? Color.White, slot.Offset));
                    }
                }

                var appearance = CompOrNull<AppearanceComponent>(item);
                var toggled = appearance != null &&
                    _portraitAppearance.TryGetData<bool>(item, ToggleableVisuals.Enabled, out var enabled, appearance) && enabled;
                var toggleColor = appearance != null &&
                    _portraitAppearance.TryGetData<Color>(item, ToggleableVisuals.Color, out var color, appearance) ? color : (Color?) null;
                equipment.Add(new DepartmentRadioPortraitEquipment(order, slot.Name, MetaData(item).EntityPrototype?.ID, rsi,
                    slot.Offset, toggled, toggleColor, layers));
            }
        }

        return body.Count == 0 && equipment.Count == 0
            ? null
            : new DepartmentRadioPortrait(species, showFace && body.Count > 0, body, equipment);
    }

    private static DepartmentRadioPortraitLayer Layer(int order, PrototypeLayerData data, Color color, Vector2 offset) =>
        new(order, data.RsiPath, data.State, data.TexturePath, color, (data.Offset ?? Vector2.Zero) + offset,
            data.Scale ?? Vector2.One, data.Rotation ?? Angle.Zero);

    private static int? PortraitOrder(HumanoidVisualLayers layer) => layer switch
    {
        HumanoidVisualLayers.Head => 0,
        HumanoidVisualLayers.Snout => 10,
        HumanoidVisualLayers.Eyes => 20,
        HumanoidVisualLayers.Eyelids => 30,
        HumanoidVisualLayers.OverEyes => 40,
        HumanoidVisualLayers.SnoutCover => 90,
        HumanoidVisualLayers.FacialHair => 100,
        HumanoidVisualLayers.Hair => 110,
        HumanoidVisualLayers.HeadSide => 120,
        HumanoidVisualLayers.HeadTop or HumanoidVisualLayers.Special => 130,
        _ => null,
    };

    private static int? ClothingOrder(string slot) => slot switch
    {
        "ears" => 50,
        "eyes" => 60,
        "outerClothing" => 70,
        "mask" => 140,
        "head" => 150,
        _ => null,
    };
}
