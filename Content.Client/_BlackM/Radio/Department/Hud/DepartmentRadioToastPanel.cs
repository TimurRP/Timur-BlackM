using System.Numerics;
using Content.Shared._BlackM.Radio;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Radio;

internal sealed class DepartmentRadioToastPanel : Control
{
    public const float PreferredWidth = 396f;
    public const float MinimumWidth = 154f;

    private const int CaseHeight = 36;
    private const int LcdLeft = 37;
    private const int LcdRight = 29;
    private const float TextInset = 6f;
    private const float TextGutter = 6f;
    private const int PortraitStretchRow = 27;
    private const int DisplayStretchRow = 18;
    private const int SpeakerStretchRow = 31;

    private static readonly Color Ink = Color.FromHex("#253022");
    private static readonly Color Divider = Color.FromHex("#5D6947");

    private readonly Texture _shell;
    private readonly PortraitAperture _portrait;
    private readonly RichTextLabel _text;

    public DepartmentRadioToastPanel(DepartmentRadioLine line, Stylesheet style, Texture shell, Control? avatar = null)
    {
        Name = "DepartmentRadioToast";
        MouseFilter = MouseFilterMode.Ignore;
        Modulate = Color.White.WithAlpha(0f);

        _shell = shell;
        _portrait = new PortraitAperture(avatar ?? new DepartmentRadioPortraitControl(line));
        _text = new RichTextLabel
        {
            Name = "DepartmentRadioToastText",
            Stylesheet = style,
            MouseFilter = MouseFilterMode.Ignore,
            RectClipContent = true,
            VerticalAlignment = VAlignment.Top,
            OutlineThicknessOverride = 0f,
        };

        var message = new FormattedMessage();
        message.AddText(line.Sender);
        message.PushColor(Divider);
        message.AddText(" | ");
        message.Pop();
        message.AddText(line.Text);
        _text.SetMessage(message, Ink);

        AddChild(_portrait);
        AddChild(_text);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var width = MathF.Min(availableSize.X, PreferredWidth);
        var lineWidth = MathF.Max(0f, width - LcdLeft - LcdRight - 2f * TextInset);
        _portrait.Measure(new Vector2(30f, 24f));
        _text.Measure(new Vector2(lineWidth, float.PositiveInfinity));
        return new Vector2(width, MathF.Max(CaseHeight, MathF.Ceiling(_text.DesiredSize.Y) + TextGutter * 2f));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var moduleY = ModuleY(finalSize.Y);
        _portrait.Arrange(UIBox2.FromDimensions(new Vector2(4f, moduleY + 4f), new Vector2(30f, 24f)));

        var lineWidth = MathF.Max(0f, finalSize.X - LcdLeft - LcdRight - 2f * TextInset);
        var top = MathF.Max(TextGutter, MathF.Floor((finalSize.Y - _text.DesiredSize.Y) / 2f));
        _text.Arrange(UIBox2.FromDimensions(new Vector2(LcdLeft + TextInset, top),
            new Vector2(lineWidth, MathF.Max(0f, finalSize.Y - top - TextGutter))));
        return finalSize;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (Width < MinimumWidth || Height < CaseHeight)
            return;

        if (Width == PreferredWidth && Height == CaseHeight)
        {
            handle.DrawTextureRect(_shell, PixelSizeBox);
            return;
        }

        var displayEnd = Width - LcdRight;
        var sourceDisplayEnd = (int) PreferredWidth - LcdRight;
        DrawColumn(handle, 0, LcdLeft, 0f, LcdLeft, PortraitStretchRow);
        DrawColumn(handle, LcdLeft, sourceDisplayEnd, LcdLeft, displayEnd, DisplayStretchRow);
        DrawColumn(handle, sourceDisplayEnd, (int) PreferredWidth, displayEnd, Width, SpeakerStretchRow);
    }

    private void DrawColumn(DrawingHandleScreen handle, int left, int right, float x, float endX, int stretchRow)
    {
        var extra = Height - CaseHeight;
        if (extra <= 0f)
        {
            DrawSlice(handle, x, 0f, endX, CaseHeight, new UIBox2(left, 0, right, CaseHeight));
            return;
        }

        var seam = stretchRow + 1;
        DrawSlice(handle, x, 0f, endX, stretchRow, new UIBox2(left, 0, right, stretchRow));
        DrawSlice(handle, x, stretchRow, endX, seam + extra, new UIBox2(left, stretchRow, right, seam));
        DrawSlice(handle, x, seam + extra, endX, Height, new UIBox2(left, seam, right, CaseHeight));
    }

    private void DrawSlice(DrawingHandleScreen handle, float x, float y, float right, float bottom, UIBox2 source)
    {
        var scale = UIScale;
        var target = new UIBox2(MathF.Round(x * scale), MathF.Round(y * scale),
            MathF.Round(right * scale), MathF.Round(bottom * scale));
        handle.DrawTextureRectRegion(_shell, target, source);
    }

    private static float ModuleY(float height) => MathF.Floor((height - CaseHeight) / 2f);

    private sealed class PortraitAperture : Control
    {
        private readonly Control _inner;

        public PortraitAperture(Control inner)
        {
            RectClipContent = true;
            MouseFilter = MouseFilterMode.Ignore;
            _inner = inner;
            AddChild(_inner);
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            _inner.Measure(new Vector2(36f, 24f));
            return new Vector2(30f, 24f);
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            _inner.Arrange(UIBox2.FromDimensions(new Vector2((finalSize.X - 36f) / 2f, 0f), new Vector2(36f, 24f)));
            return finalSize;
        }
    }
}