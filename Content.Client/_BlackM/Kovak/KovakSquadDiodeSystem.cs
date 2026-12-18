// SPDX-FileCopyrightText: 2026 BlackM Project
// SPDX-License-Identifier: CC-BY-SA-3.0

using Content.Client.Clothing;
using Content.Shared._BlackM.Kovak;
using Content.Shared._BlackM.SecurityCommand;
using Content.Shared.Clothing;

namespace Content.Client._BlackM.Kovak;

public sealed partial class KovakSquadDiodeSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<KovakSquadDiodeComponent, GetEquipmentVisualsEvent>(OnGetVisuals,
            after: [typeof(ClientClothingSystem)]);
    }

    private void OnGetVisuals(Entity<KovakSquadDiodeComponent> ent, ref GetEquipmentVisualsEvent args)
    {
        if (args.Slot != ent.Comp.Slot || args.Layers.Count == 0 ||
            !TryComp<AppearanceComponent>(args.Equipee, out var appearance) ||
            !_appearance.TryGetData<Color>(args.Equipee, SecurityCommandVisuals.SquadColor, out var color, appearance))
            return;

        args.Layers.Add(($"{args.Slot}-kovak-diode", new PrototypeLayerData
        {
            RsiPath = ent.Comp.Mask.RsiPath.ToString(),
            State = ent.Comp.Mask.RsiState,
            Scale = args.Layers[0].Item2.Scale,
            Shader = "unshaded",
            Color = color,
        }));
    }
}
