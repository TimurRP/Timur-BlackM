using System.Numerics;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared.Materials;
using Content.Shared.Research.Prototypes;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.Ams;

public sealed class AmsGuideWindow : FancyWindow
{
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly IEntityManager _entities = default!;

    private static readonly ProtoId<TechnologyPrototype> Research = "AmsPartsResearch";
    private static readonly (EntProtoId Part, string Name, string Source, EntProtoId? Machine)[] Parts =
    [
        ("AmsPartCore", "ams-part-core", "ams-parts-source-research", null),
        ("AmsPartCoil", "ams-part-coil", "ams-parts-source-contract", "ComputerAmsCoilFabricator"),
        ("AmsPartLens", "ams-part-lens", "ams-parts-source-contract", "ComputerAmsLensFabricator"),
        ("AmsPartCell", "ams-part-cell", "ams-parts-source-materials", "ComputerAmsCellFabricator"),
        ("AmsPartStabilizer", "ams-part-stabilizer", "ams-parts-source-find", "ComputerAmsStabilizerFabricator"),
        ("AmsPartCasing", "ams-part-casing", "ams-parts-source-materials", "ComputerAmsCasingFabricator"),
    ];

    public AmsGuideWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("ams-parts-acquisition-title");
        MinSize = new Vector2(620, 365);
        SetSize = new Vector2(690, 440);

        var list = Column(5);
        var selector = new ScrollContainer { HScrollEnabled = false, MinWidth = 210, Children = { list } };
        var pages = new TabContainer { TabsVisible = false, HorizontalExpand = true };
        var group = new ButtonGroup(isNoneSetAllowed: false);
        var sprites = _entities.System<SpriteSystem>();

        foreach (var (id, name, source, machine) in Parts)
        {
            var part = _prototypes.Index(id);
            var title = Capitalize(part.Name);
            var icon = sprites.GetPrototypeIcon(part).Default;
            var button = new PartButton { Group = group, MinHeight = 56, ToolTip = title };
            var labels = Column(2);
            labels.AddChild(new Label { Text = Loc.GetString(name), StyleClasses = { StyleClass.LabelKeyText } });
            labels.AddChild(new Label { Text = Loc.GetString(source), StyleClasses = { StyleClass.LabelSubText } });
            var entry = WithIcon(icon, 32, labels);
            entry.Margin = new Thickness(9, 4);
            button.AddChild(entry);
            list.AddChild(button);

            var index = pages.ChildCount;
            button.OnPressed += _ => pages.CurrentTab = index;
            var page = Column(10);
            page.Margin = new Thickness(12, 10);
            var header = Column(3);
            header.AddChild(new Label { Text = title, StyleClasses = { StyleClass.LabelHeading }, ClipText = true, ToolTip = title });
            header.AddChild(TextBlock(machine is { } fabricator
                ? Capitalize(_prototypes.Index(fabricator).Name)
                : Loc.GetString("ams-parts-research", ("name", Loc.GetString(_prototypes.Index(Research).Name)))));
            page.AddChild(WithIcon(icon, 64, header));
            page.AddChild(new Separator { StyleClasses = { StyleClass.LowDivider } });
            page.AddChild(TextBlock(Loc.GetString($"ams-parts-acquisition-{id.Id}")));
            page.AddChild(new Separator { StyleClasses = { StyleClass.LowDivider } });

            if (machine == null)
                AddResearch(page, sprites);
            else
                AddRecipe(page, sprites, id);

            pages.AddChild(new ScrollContainer { HScrollEnabled = false, Children = { page } });
        }

        ContentsContainer.AddChild(new BoxContainer
        {
            Margin = new Thickness(10, 8, 10, 10),
            SeparationOverride = 10,
            Children = { selector, pages },
        });
    }

    private void AddResearch(BoxContainer page, SpriteSystem sprites)
    {
        var research = _prototypes.Index(Research);
        page.AddChild(new Label
        {
            Text = Loc.GetString("ams-parts-research-cost", ("points", research.Cost)),
            StyleClasses = { StyleClass.LabelHeading },
        });

        if (research.TechnologyPrerequisites.Count == 0)
            return;

        page.AddChild(new Label { Text = Loc.GetString("ams-parts-prerequisites"), StyleClasses = { StyleClass.LabelWeak } });
        foreach (var id in research.TechnologyPrerequisites)
        {
            var prerequisite = _prototypes.Index(id);
            page.AddChild(WithIcon(sprites.Frame0(prerequisite.Icon), 32, TextBlock(Loc.GetString(prerequisite.Name))));
        }
    }

    private void AddRecipe(BoxContainer page, SpriteSystem sprites, EntProtoId id)
    {
        if (!_prototypes.TryIndex<LatheRecipePrototype>(id.Id, out var recipe))
        {
            page.AddChild(TextBlock(Loc.GetString("ams-fabricator-no-recipe")));
            return;
        }

        var heading = new BoxContainer { SeparationOverride = 8 };
        heading.AddChild(new Label
        {
            Text = Loc.GetString("ams-parts-materials"),
            StyleClasses = { StyleClass.LabelKeyText },
            HorizontalExpand = true,
        });
        heading.AddChild(new Label
        {
            Text = Loc.GetString("ams-fabricator-duration", ("seconds", recipe.CompleteTime.TotalSeconds)),
            StyleClasses = { StyleClass.LabelWeak },
        });
        page.AddChild(heading);

        var materials = _entities.System<SharedMaterialStorageSystem>();
        var rows = Column(4);
        foreach (var (materialId, amount) in recipe.Materials)
        {
            var material = _prototypes.Index(materialId);
            var quantity = (double) amount / Math.Max(1, materials.GetSheetVolume(material));
            var name = TextBlock(Capitalize(Loc.GetString(material.Name)));
            name.Margin = new Thickness(0, 0, 76, 0);
            var count = Column(0);
            count.HorizontalAlignment = HAlignment.Right;
            count.AddChild(new Label
            {
                Text = Loc.GetString("ams-parts-quantity", ("count", quantity)),
                HorizontalAlignment = HAlignment.Right,
                StyleClasses = { StyleClass.LabelKeyText },
            });
            count.AddChild(new Label { Text = Loc.GetString(material.Unit), StyleClasses = { StyleClass.LabelSubText } });
            var line = new Control { Children = { name, count } };
            var row = WithIcon(sprites.Frame0(material.Icon), 32, line);
            row.Margin = new Thickness(8, 3);
            rows.AddChild(new PanelContainer { StyleClasses = { StyleClass.PanelDark }, Children = { row } });
        }

        page.AddChild(rows);
    }

    private static string Capitalize(string name) => Loc.GetString("ams-parts-name", ("name", name));

    private static RichTextLabel TextBlock(string text)
    {
        var label = new RichTextLabel { VerticalAlignment = VAlignment.Center };
        label.SetMessage(text);
        return label;
    }

    private static BoxContainer Column(int separation) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = separation,
    };

    private static BoxContainer WithIcon(Texture texture, int size, Control text)
    {
        text.VerticalAlignment = VAlignment.Center;
        text.HorizontalExpand = true;
        var icon = new TextureRect
        {
            Texture = texture,
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            SetSize = new Vector2(size),
            VerticalAlignment = VAlignment.Center,
        };
        return new BoxContainer { SeparationOverride = 10, Children = { icon, text } };
    }

    private sealed class PartButton : ContainerButton
    {
        private static readonly StyleBoxFlat Normal = new(Color.FromHex("#232328"));
        private static readonly StyleBoxFlat Hover = new(Color.FromHex("#303036"));
        private static readonly StyleBoxFlat Selected = new(Color.FromHex("#3A3A42"))
        {
            BorderColor = Color.FromHex("#CACAD0"),
            BorderThickness = new Thickness(3, 0, 0, 0),
            ContentMarginLeftOverride = 0,
        };

        protected override void DrawModeChanged()
        {
            base.DrawModeChanged();
            StyleBoxOverride = DrawMode switch
            {
                DrawModeEnum.Pressed => Selected,
                DrawModeEnum.Hover => Hover,
                _ => Normal,
            };
        }
    }
}
