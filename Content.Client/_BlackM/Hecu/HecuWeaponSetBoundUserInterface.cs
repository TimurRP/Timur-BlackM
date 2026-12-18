using Content.Client.UserInterface.Controls;
using Content.Shared._BlackM.Hecu;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.Hecu;

public sealed partial class HecuWeaponSetBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    protected override void Open()
    {
        base.Open();

        if (!EntMan.TryGetComponent<HecuWeaponSetSelectorComponent>(Owner, out var selector))
            return;

        var options = new List<RadialMenuOptionBase>();
        foreach (var id in selector.Sets)
        {
            if (!_prototypes.TryIndex(id, out var set))
                continue;

            options.Add(new RadialMenuActionOption<ProtoId<HecuWeaponSetPrototype>>(SelectSet, id)
            {
                IconSpecifier = RadialMenuIconSpecifier.With(set.Icon),
                ToolTip = Loc.GetString(set.Label),
                Order = options.Count,
            });
        }

        var menu = this.CreateWindow<SimpleRadialMenu>();
        menu.SetButtons(options);
        menu.OpenOverMouseScreenPosition();
    }

    private void SelectSet(ProtoId<HecuWeaponSetPrototype> set)
    {
        SendMessage(new HecuWeaponSetSelectedMessage(set));
    }
}
