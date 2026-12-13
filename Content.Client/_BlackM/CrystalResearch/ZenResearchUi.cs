using System.Numerics;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.CrystalResearch;

internal static class ZenResearchUi
{
    public static readonly Color Ink = Color.FromHex("#E2E2E6");
    public static readonly Color Muted = Color.FromHex("#A8A8B0");
    public static readonly Color Warning = Color.FromHex("#F19389");
    private static readonly StyleBoxFlat NormalFill = new(Color.FromHex("#CACAD0"));
    private static readonly StyleBoxFlat WarningFill = new(Warning);

    public static BoxContainer Column(int separation = 10) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        HorizontalExpand = true,
        SeparationOverride = separation,
    };

    public static Label Label(string text = "", string style = StyleClass.LabelKeyText) => new()
    {
        Text = text,
        StyleClasses = { style },
        HorizontalExpand = true,
        ClipText = true,
    };

    public static RichTextLabel Text(string text = "")
    {
        var label = new RichTextLabel { HorizontalExpand = true, VerticalAlignment = Control.VAlignment.Center };
        label.SetMessage(text);
        return label;
    }

    public static Separator Divider() => new() { StyleClasses = { StyleClass.LowDivider } };

    public static Texture? Icon(string id)
    {
        if (!IoCManager.Resolve<IPrototypeManager>().TryIndex<EntityPrototype>(id, out var prototype))
            return null;
        return IoCManager.Resolve<IEntityManager>().System<SpriteSystem>().GetPrototypeIcon(prototype).Default;
    }

    public static TextureRect Image(int size, string? id = null) => new()
    {
        Texture = id == null ? null : Icon(id),
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        SetSize = new Vector2(size),
        VerticalAlignment = Control.VAlignment.Center,
    };

    public static BoxContainer WithIcon(TextureRect icon, Control text)
    {
        text.VerticalAlignment = Control.VAlignment.Center;
        text.HorizontalExpand = true;
        return new BoxContainer { SeparationOverride = 10, Children = { icon, text } };
    }

    public static PanelContainer Row(Control child)
    {
        child.Margin = new Thickness(8, 5);
        return new PanelContainer { StyleClasses = { StyleClass.PanelDark }, Children = { child } };
    }

    public static ScrollContainer Scroll(Control child) => new()
    {
        HScrollEnabled = false,
        HorizontalExpand = true,
        VerticalExpand = true,
        Children = { child },
    };

    public static BoxContainer Columns(Control sidebar, Control page, int width = 210)
    {
        sidebar.HorizontalExpand = false;
        sidebar.SetWidth = width;
        page.HorizontalExpand = true;
        return new BoxContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            SeparationOverride = 10,
            Children = { sidebar, page },
        };
    }

    public static BoxContainer Body()
    {
        var root = Column();
        root.Margin = new Thickness(10, 8, 10, 10);
        return root;
    }

    public static BoxContainer Page()
    {
        var page = Column();
        page.Margin = new Thickness(12, 10);
        return page;
    }

    public static ProgressBar Gauge() => new()
    {
        MinValue = 0,
        MaxValue = 1,
        SetHeight = 8,
        HorizontalExpand = true,
        BackgroundStyleBoxOverride = new StyleBoxFlat(Color.FromHex("#3A3A42")),
        ForegroundStyleBoxOverride = NormalFill,
    };

    public static void SetInstability(ProgressBar bar, float instability)
    {
        bar.Value = Math.Clamp(instability / 100f, 0f, 1f);
        bar.ForegroundStyleBoxOverride = instability >= 75f ? WarningFill : NormalFill;
    }

    public sealed class EntryButton : ContainerButton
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
