using System.Numerics;
using Content.Shared._BlackM.Ams;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Research.Prototypes;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.Ams;

public sealed class AmsGuideBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private static readonly EntProtoId[] Parts =
    [
        "AmsPartCore", "AmsPartCoil", "AmsPartLens", "AmsPartCell", "AmsPartStabilizer", "AmsPartCasing",
    ];

    private static readonly ProtoId<TechnologyPrototype> Research = "AmsPartsResearch";

    protected override void Open()
    {
        base.Open();
        var window = this.CreateWindow<DefaultWindow>();
        window.Title = Loc.GetString("ams-parts-acquisition-title");
        window.SetSize = new Vector2(540, 455);
        var prototype = IoCManager.Resolve<IPrototypeManager>();
        var materials = EntMan.System<SharedMaterialStorageSystem>();
        var researchCost = prototype.Index(Research).Cost;
        var rows = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 9 };
        window.Contents.AddChild(new ScrollContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            Children = { rows },
        });

        foreach (var id in Parts)
        {
            var args = new List<(string, object)> { ("points", researchCost) };
            if (prototype.TryIndex<LatheRecipePrototype>(id.Id, out var recipe))
            {
                foreach (var (materialId, amount) in recipe.Materials)
                {
                    var unitSize = materials.GetSheetVolume(prototype.Index(materialId));
                    args.Add((materialId.Id.ToLowerInvariant(), (double) amount / Math.Max(1, unitSize)));
                }
            }

            rows.AddChild(new Label { Text = prototype.Index(id).Name });
            var description = new RichTextLabel();
            description.SetMessage(Loc.GetString($"ams-parts-acquisition-{id.Id}", args.ToArray()));
            rows.AddChild(description);
        }
    }
}
