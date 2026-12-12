using Content.Shared.Inventory;

namespace Content.Shared.Humanoid;

public abstract partial class SharedHideableHumanoidLayersSystem
{
    public bool IsBlackMDescriptionLayerHidden(EntityUid uid, HumanoidVisualLayers layer) =>
        TryComp<HideableHumanoidLayersComponent>(uid, out var comp) && comp.HiddenLayers.TryGetValue(layer, out var slots) && slots != SlotFlags.NONE;
}
