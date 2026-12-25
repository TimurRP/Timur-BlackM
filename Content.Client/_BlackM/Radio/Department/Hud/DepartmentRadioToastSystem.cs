using System.Numerics;
using Content.Client._BlackM.WelcomeMessage;
using Content.Client.Gameplay;
using Content.Client.Resources;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Shared._BlackM.CCVar;
using Content.Shared._BlackM.Radio;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client._BlackM.Radio;

public sealed partial class DepartmentRadioToastSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IStateManager _states = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IConfigurationManager _config = default!;

    private const float Edge = 8f;
    private const float RowGap = 4f;
    private const float EntrySeconds = 0.25f;
    private const float ExitSeconds = 0.55f;
    private const float EntryRise = 5f;
    private const int MaxRows = 3;
    private const string Face = "/Fonts/_BlackM/Rules/IBMPlexSans-SemiBold.ttf";
    private const string ShellPath = "/Textures/_BlackM/Interface/DepartmentRadio/radio_hud.png";
    private readonly List<Toast> _rows = new(MaxRows);
    private Stylesheet? _style;
    private Texture? _shell;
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
        CloseToastPositionEdit();
        Clear();
        base.Shutdown();
    }

    private void OnStateChanged(StateChangedEventArgs args)
    {
        CloseToastPositionEdit();
        Clear();
    }

    private void OnAlert(DepartmentRadioAlertEvent ev)
    {
        if (_states.CurrentState is not GameplayStateBase || _players.LocalEntity is not {} viewer ||
            _ui.ActiveScreen?.GetWidget<MainViewport>()?.Parent is not LayoutContainer parent)
            return;

        if (_viewer != viewer || _rows.Count > 0 && _rows[0].Content.Parent != parent)
            Clear();

        _viewer = viewer;
        var line = ev.Line;

        _style ??= CreateTextStyle(_resources);

        if (_rows.Count == MaxRows)
            RemoveAt(0);

        _shell ??= _resources.GetTexture(ShellPath);
        var content = new DepartmentRadioToastPanel(line, _style, _shell);
        parent.AddChild(content);
        LayoutContainer.SetAnchorPreset(content, LayoutContainer.LayoutPreset.TopLeft);
        LayoutContainer.SetGrowHorizontal(content, LayoutContainer.GrowDirection.Constrain);
        _rows.Add(new Toast(content, Math.Clamp(4.5f + line.Text.Length * 0.035f, 5f, 10f)));
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        UpdateToastPositionEdit();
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

        for (var i = _rows.Count - 1; i >= 0; i--)
        {
            var row = _rows[i];
            row.Age += frameTime;
            if (row.Age >= row.Lifetime)
                RemoveAt(i);
        }

        if (_rows.Count == 0)
            return;

        var relative = new Vector2(
            _config.GetCVar(BlackMCVars.RadioToastPositionX),
            _config.GetCVar(BlackMCVars.RadioToastPositionY));
        if (float.IsFinite(relative.X) && float.IsFinite(relative.Y) && relative.X >= 0f && relative.Y >= 0f)
        {
            var customWidth = ResolveToastWidth(parent.Size);
            var stackHeight = MeasureStack(customWidth, parent.Height - Edge * 2f);
            var customOrigin = ResolveToastOrigin(parent.Size, new Vector2(customWidth, stackHeight), relative);
            ArrangeStack(customOrigin.X + customWidth, customOrigin.Y + stackHeight, parent.Height - Edge);
            return;
        }

        var (right, width, bottom) = GetDefaultToastPlacement(screen, parent, hotbar, slots);
        var topLimit = MathF.Max(Edge, bottom - parent.Height * 0.4f);
        MeasureStack(width, bottom - topLimit);
        ArrangeStack(right, bottom, parent.Height);
    }

    private float MeasureStack(float width, float availableHeight)
    {
        var stackHeight = 0f;
        for (var i = _rows.Count - 1; i >= 0; i--)
        {
            var row = _rows[i];
            var content = row.Content;
            row.Height = 0f;
            if (width < DepartmentRadioToastPanel.MinimumWidth || availableHeight <= 0f)
            {
                content.Visible = false;
                continue;
            }

            content.Visible = true;
            content.MaxWidth = width;
            content.Measure(new Vector2(width, float.PositiveInfinity));
            var height = MathF.Ceiling(content.DesiredSize.Y);
            var gap = stackHeight > 0f ? RowGap : 0f;
            if (stackHeight + gap + height > availableHeight)
            {
                content.Visible = false;
                continue;
            }

            row.Height = height;
            row.Width = MathF.Min(width, MathF.Ceiling(content.DesiredSize.X) + 1f);
            stackHeight += gap + height;
        }

        return stackHeight;
    }

    private void ArrangeStack(float right, float bottom, float bottomLimit)
    {
        for (var i = _rows.Count - 1; i >= 0; i--)
        {
            var row = _rows[i];
            if (row.Height <= 0f)
                continue;

            var top = bottom - row.Height;
            var entered = SmoothUnit(row.Age / EntrySeconds);
            var remaining = 1f - entered;
            var rise = MathF.Min(EntryRise * remaining * remaining, MathF.Max(0f, bottomLimit - bottom));
            var fadeOut = SmoothUnit((row.Lifetime - row.Age) / ExitSeconds);
            var content = row.Content;
            content.Modulate = Color.White.WithAlpha(entered * fadeOut);
            LayoutContainer.SetMarginLeft(content, right - row.Width);
            LayoutContainer.SetMarginRight(content, right);
            LayoutContainer.SetMarginTop(content, top + rise);
            LayoutContainer.SetMarginBottom(content, bottom + rise);
            bottom = top - RowGap;
        }
    }

    internal static float ResolveToastWidth(Vector2 viewport)
    {
        return MathF.Min(DepartmentRadioToastPanel.PreferredWidth,
            MathF.Max(0f, MathF.Min(viewport.X * 0.65f, viewport.X - 2f * Edge)));
    }

    internal static Vector2 ResolveToastOrigin(Vector2 viewport, Vector2 stack, Vector2 relative)
    {
        var edge = new Vector2(Edge);
        var travel = Vector2.Max(Vector2.Zero, viewport - stack - 2f * edge);
        return edge + travel * Vector2.Clamp(relative, Vector2.Zero, Vector2.One);
    }

    internal static Vector2 NormalizeToastOrigin(Vector2 viewport, Vector2 stack, Vector2 origin)
    {
        var edge = new Vector2(Edge);
        var travel = Vector2.Max(Vector2.Zero, viewport - stack - 2f * edge);
        var fromEdge = origin - edge;
        return new Vector2(
            travel.X > 0f ? Math.Clamp(fromEdge.X / travel.X, 0f, 1f) : 0.5f,
            travel.Y > 0f ? Math.Clamp(fromEdge.Y / travel.Y, 0f, 1f) : 0.5f);
    }

    internal static DepartmentRadioToastPanel CreatePreviewToast()
    {
        var resources = IoCManager.Resolve<IResourceCache>();
        var head = resources.GetResource<RSIResource>("/Textures/Mobs/Species/Human/parts.rsi").RSI["head_m"].Frame0;
        var portrait = new TextureRect
        {
            Name = "RadioPortrait",
            Texture = WelcomeMessageSystem.CropPortrait(head, new Vector2i(7, 0), new Vector2i(18, 12)),
            Stretch = TextureRect.StretchMode.Scale,
            MouseFilter = Control.MouseFilterMode.Ignore,
            Modulate = Color.FromHex("#C69C79"),
        };
        var sender = Robust.Shared.Localization.Loc.GetString("blackm-dept-radio-operator-id", ("number", "001"));
        var text = Robust.Shared.Localization.Loc.GetString("blackm-radio-toast-preview-text");
        var line = new DepartmentRadioLine(string.Empty, sender, text, null, null);
        return new DepartmentRadioToastPanel(line, CreateTextStyle(resources), resources.GetTexture(ShellPath), portrait)
        {
            Modulate = Color.White,
        };
    }

    private static Stylesheet CreateTextStyle(IResourceCache resources)
        => new([StylesheetHelpers.Element<RichTextLabel>().Prop(Label.StylePropertyFont, resources.GetFont(Face, 12))]);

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

    private sealed class Toast(DepartmentRadioToastPanel content, float lifetime)
    {
        public readonly DepartmentRadioToastPanel Content = content;
        public readonly float Lifetime = lifetime;
        public float Age;
        public float Width;
        public float Height;
    }
}