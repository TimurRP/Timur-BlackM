using System.Numerics;
using Content.Client._BlackM.NeedsHud;
using Content.Client.Gameplay;
using Content.Client.Resources;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Shared._BlackM.Radio;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._BlackM.Radio;

public sealed partial class DepartmentRadioToastSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IStateManager _states = default!;
    [Dependency] private IResourceCache _resources = default!;

    private const float Edge = 8f;
    private const float EntrySeconds = 0.25f;
    private const float ExitSeconds = 0.55f;
    private const float EntryRise = 5f;
    private const int MaxRows = 3;
    private const float MinRowWidth = 62f;
    private const string Face = "/Fonts/_BlackM/Rules/IBMPlexSans-SemiBold.ttf";
    private static readonly Color TextTint = Color.FromHex("#A8B9AE");
    private static readonly Color TextOutline = Color.FromHex("#131A17E6");
    private readonly List<Toast> _rows = new(MaxRows);
    private Stylesheet? _style;
    private EntityUid? _viewer;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<DepartmentRadioAlertEvent>(OnAlert);
        _states.OnStateChanged += OnStateChanged;
    }

    public override void Shutdown()
    {
        _states.OnStateChanged -= OnStateChanged;
        Clear();
        base.Shutdown();
    }

    private void OnStateChanged(StateChangedEventArgs args) => Clear();

    private void OnAlert(DepartmentRadioAlertEvent ev)
    {
        if (_states.CurrentState is not GameplayStateBase || _players.LocalEntity is not {} viewer ||
            _ui.ActiveScreen?.GetWidget<MainViewport>()?.Parent is not LayoutContainer parent)
            return;

        if (_viewer != viewer || _rows.Count > 0 && _rows[0].Content.Parent != parent)
            Clear();

        _viewer = viewer;
        var line = ev.Line;

        _style ??= new Stylesheet([StylesheetHelpers.Element<RichTextLabel>()
            .Prop(Label.StylePropertyFont, _resources.GetFont(Face, 13))]);

        var label = new RichTextLabel
        {
            Name = "DepartmentRadioToastText",
            Stylesheet = _style,
            HorizontalExpand = true,
            VerticalAlignment = Control.VAlignment.Top,
            Margin = new Thickness(0f, 2f, 0f, 0f),
            MouseFilter = Control.MouseFilterMode.Ignore,
            OutlineThicknessOverride = 1.25f,
            OutlineColorOverride = TextOutline,
            RectClipContent = true,
        };
        label.SetMessage($"{line.Sender}: {line.Text}", TextTint);

        if (_rows.Count == MaxRows)
            RemoveAt(0);

        var content = new BoxContainer
        {
            Name = "DepartmentRadioToast",
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            MouseFilter = Control.MouseFilterMode.Ignore,
            Modulate = Color.White.WithAlpha(0f),
            Children = { new DepartmentRadioPortraitControl(line), label },
        };
        parent.AddChild(content);
        LayoutContainer.SetAnchorPreset(content, LayoutContainer.LayoutPreset.TopLeft);
        LayoutContainer.SetGrowHorizontal(content, LayoutContainer.GrowDirection.Constrain);
        _rows.Add(new Toast(content, Math.Clamp(4.5f + line.Text.Length * 0.035f, 5f, 10f)));
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_rows.Count == 0)
            return;

        var screen = _ui.ActiveScreen;
        if (_viewer != _players.LocalEntity || _states.CurrentState is not GameplayStateBase ||
            screen?.GetWidget<MainViewport>()?.Parent is not LayoutContainer parent ||
            _rows[0].Content.Parent != parent || screen.GetWidget<HotbarGui>() is not { } hotbar ||
            !hotbar.VisibleInTree || hotbar.HandContainer.Parent is not { Width: > 0f, Height: > 0f } slots)
        {
            Clear();
            return;
        }

        var origin = parent.GlobalPosition;
        var right = Math.Clamp(slots.GlobalPosition.X + slots.Width - origin.X, Edge, MathF.Max(Edge, parent.Width - Edge));
        var width = MathF.Min(390f, MathF.Min(parent.Width * 0.65f, right - Edge));
        var bottom = slots.GlobalPosition.Y - origin.Y;
        if (hotbar.SingleStorageContainer.ChildCount > 0 || hotbar.LeftStorageContainer.ChildCount > 0 ||
            hotbar.RightStorageContainer.ChildCount > 0)
            bottom = MathF.Min(bottom, hotbar.GlobalPosition.Y - origin.Y);

        if (screen.GetWidget<VitalsHud>()?.ShelfTopPixels is {} shelf)
            bottom = MathF.Min(bottom, (shelf - parent.GlobalPixelPosition.Y) / parent.UIScale);

        bottom -= Edge;
        var topLimit = MathF.Max(Edge, bottom - parent.Height * 0.4f);
        for (var i = _rows.Count - 1; i >= 0; i--)
        {
            var row = _rows[i];
            row.Age += frameTime;
            if (row.Age >= row.Lifetime)
            {
                RemoveAt(i);
                continue;
            }

            var content = row.Content;
            if (width < MinRowWidth)
            {
                content.Visible = false;
                continue;
            }

            content.Visible = true;
            content.MaxWidth = width;
            content.Measure(new Vector2(width, float.PositiveInfinity));
            var height = MathF.Ceiling(content.DesiredSize.Y);
            var rowWidth = MathF.Min(width, MathF.Ceiling(content.DesiredSize.X) + 1f);
            var top = bottom - height;
            if (top < topLimit)
            {
                content.Visible = false;
                continue;
            }

            var entered = SmoothUnit(row.Age / EntrySeconds);
            var remaining = 1f - entered;
            var rise = EntryRise * remaining * remaining;
            var fadeOut = SmoothUnit((row.Lifetime - row.Age) / ExitSeconds);
            content.Modulate = Color.White.WithAlpha(entered * fadeOut);
            LayoutContainer.SetMarginLeft(content, right - rowWidth);
            LayoutContainer.SetMarginRight(content, right);
            LayoutContainer.SetMarginTop(content, top + rise);
            LayoutContainer.SetMarginBottom(content, bottom + rise);
            bottom = top - 4f;
        }
    }

    private void RemoveAt(int index)
    {
        var content = _rows[index].Content;
        _rows.RemoveAt(index);
        if (!content.Disposed)
        {
            content.Orphan();
            content.Dispose();
        }
    }

    private void Clear()
    {
        for (var i = _rows.Count - 1; i >= 0; i--)
            RemoveAt(i);

        _viewer = null;
    }

    private static float SmoothUnit(float value)
    {
        var t = Math.Clamp(value, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private sealed class Toast(BoxContainer content, float lifetime)
    {
        public readonly BoxContainer Content = content;
        public readonly float Lifetime = lifetime;
        public float Age;
    }
}