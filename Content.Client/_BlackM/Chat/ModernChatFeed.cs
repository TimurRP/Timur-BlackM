using System;
using System.Collections.Generic;
using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Chat;

public sealed class ModernChatFeed : Control
{
    private const int MaxVisibleLines = 5;
    private const float RevealDuration = 0.2f;
    private const float Gap = 2f;
    private const float Inset = 2f;
    private static readonly Color TextTint = Color.FromHex("#B5B5B5");
    private static readonly Color Outline = Color.Black.WithAlpha(0.85f);
    private readonly List<Row> _rows = new();
    private readonly ChatTypography _typography;

    internal ModernChatFeed(ChatTypography typography)
    {
        _typography = typography;
        VerticalAlignment = VAlignment.Bottom;
        MouseFilter = MouseFilterMode.Ignore;
        RectClipContent = true;
    }

    public void Append(FormattedMessage message)
    {
        if (_rows.Count == MaxVisibleLines)
        {
            RemoveChild(_rows[0].Label);
            _rows.RemoveAt(0);
        }

        var label = new RichTextLabel
        {
            VerticalAlignment = VAlignment.Stretch,
            OutlineColorOverride = Outline,
            OutlineThicknessOverride = 1f,
            Modulate = Color.White.WithAlpha(0f),
        };
        label.SetMessage(message, tagsAllowed: null);
        MakePassive(label);
        _rows.Add(new Row(label));
        AddChild(label);
        InvalidateMeasure();
    }

    public void ClearFeed()
    {
        _rows.Clear();
        RemoveAllChildren();
        InvalidateMeasure();
    }

    public void SetOpacity(float alpha)
    {
        Modulate = TextTint.WithAlpha(Math.Clamp(alpha, 0f, 1f));
    }

    private void MakePassive(Control control)
    {
        _typography.ApplyLink(control);
        control.MouseFilter = MouseFilterMode.Ignore;
        control.CanKeyboardFocus = false;
        if (control is Label label)
        {
            label.OutlineColorOverride = Outline;
            label.OutlineThicknessOverride = 1f;
        }

        foreach (var child in control.Children)
            MakePassive(child);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var changed = false;
        foreach (var row in _rows)
        {
            if (row.Progress >= 1f)
                continue;

            row.Progress = MathF.Min(1f, row.Progress + args.DeltaSeconds / RevealDuration);
            row.Label.Modulate = Color.White.WithAlpha(row.Eased);
            changed = true;
        }

        if (changed)
            InvalidateArrange();
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var width = MathF.Min(700f, availableSize.X);
        var lineSize = new Vector2(MathF.Max(0f, width - 2f * Inset), float.PositiveInfinity);
        var height = 2f * Inset;
        var remaining = MaxVisibleLines;
        for (var i = _rows.Count - 1; i >= 0 && remaining > 0; i--)
        {
            var label = _rows[i].Label;
            label.Measure(lineSize);
            var font = label.TryGetStyleProperty<Font>("font", out var styledFont)
                ? styledFont
                : UserInterfaceManager.ThemeDefaults.DefaultFont;
            var scale = label.UIScale;
            var first = font.GetHeight(scale) / scale;
            var step = Math.Max(1, (int)(font.GetLineHeight(scale) * label.LineHeightScale)) / scale;
            var natural = label.DesiredSize.Y;
            var lines = Math.Max(1, 1 + (int)MathF.Round((natural - first) / step));
            var take = Math.Min(lines, remaining);
            if (remaining < MaxVisibleLines)
                height += Gap;
            height += Math.Clamp(natural - (lines - take) * step, 0, natural);
            remaining -= take;
        }
        return new Vector2(width, MathF.Min(availableSize.Y, height));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var bottom = finalSize.Y - Inset;
        var width = MathF.Max(0f, finalSize.X - 2f * Inset);
        var lineSize = new Vector2(width, float.PositiveInfinity);
        for (var i = _rows.Count - 1; i >= 0; i--)
        {
            var row = _rows[i];
            row.Label.Measure(lineSize);
            var height = row.Label.DesiredSize.Y;
            var rise = (1f - row.Eased) * MathF.Min(10f, height);
            var top = bottom - height + rise;
            row.Label.Arrange(UIBox2.FromDimensions(Inset, top, width, height));
            bottom = top - Gap;
        }

        return finalSize;
    }

    private sealed class Row(RichTextLabel label)
    {
        public RichTextLabel Label { get; } = label;
        public float Progress { get; set; }
        public float Eased => Progress * Progress * (3f - 2f * Progress);
    }
}
