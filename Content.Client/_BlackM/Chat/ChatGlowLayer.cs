using System;
using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.Chat;

internal sealed class ChatGlowLayer : Control
{
    private static readonly ProtoId<ShaderPrototype> Effect = "ChatTextAfterglow";
    private readonly Control _content;
    private readonly Control? _scroll;
    private readonly Control? _button;
    private ShaderInstance? _shader;
    private IRenderTexture? _texture;
    private Vector4? _lastScroll;
    private Vector4? _lastButton;

    private ChatGlowLayer(Control content)
    {
        _content = content;
        HorizontalExpand = content.HorizontalExpand;
        VerticalExpand = content.VerticalExpand;
        HorizontalAlignment = content.HorizontalAlignment;
        VerticalAlignment = content.VerticalAlignment;
        MouseFilter = MouseFilterMode.Ignore;
        RectClipContent = true;
        if (content is not OutputPanel)
            return;
        foreach (var child in content.Children)
        {
            if (child is VScrollBar)
                _scroll = child;
            else if (child is Button { Name: "scrollLiveBtn" })
                _button = child;
        }
    }

    public static ChatGlowLayer Wrap(Control content)
    {
        var parent = content.Parent!;
        var index = content.GetPositionInParent();
        var layer = new ChatGlowLayer(content);
        content.Orphan();
        parent.AddChild(layer);
        layer.SetPositionInParent(index);
        layer.AddChild(content);
        return layer;
    }

    public void Unwrap()
    {
        var parent = Parent!;
        var index = GetPositionInParent();
        _content.Orphan();
        Orphan();
        parent.AddChild(_content);
        _content.SetPositionInParent(index);
        Dispose();
    }

    protected override void Draw(IRenderHandle handle)
    {
        if (!_content.Visible || _content.Modulate.A <= 0f || PixelWidth <= 0 || PixelHeight <= 0 ||
            _content is OutputPanel { EntryCount: 0 })
            return;

        if (_texture?.Size != PixelSize)
        {
            _texture?.Dispose();
            _texture = IoCManager.Resolve<IClyde>().CreateRenderTarget(PixelSize,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb),
                new TextureSampleParameters { Filter = true }, name: "chat-text-glow");
        }

        _shader ??= IoCManager.Resolve<IPrototypeManager>().Index(Effect).InstanceUnique();
        var screen = handle.DrawingHandleScreen;
        var tint = screen.Modulate;
        handle.RenderInRenderTarget(_texture, () =>
        {
            screen.SetTransform(Matrix3x2.Identity);
            handle.SetScissor(null);
            try
            {
                screen.Modulate = Color.White;
                UserInterfaceManager.RenderControl(handle, _content, _content.PixelPosition);
            }
            finally
            {
                screen.Modulate = tint;
            }
        }, Color.Black.WithAlpha(0f));

        UpdateMask("scrollBox", _scroll, ref _lastScroll);
        UpdateMask("buttonBox", _button, ref _lastButton);
        screen.UseShader(_shader);
        screen.DrawTextureRect(_texture.Texture, PixelSizeBox);
        screen.UseShader(null);
    }

    private void UpdateMask(string name, Control? control, ref Vector4? previous)
    {
        var rect = new Vector4(-8f);
        if (control is { Visible: true })
        {
            var top = _content.PixelPosition + control.PixelPosition;
            var end = top + control.PixelSize;
            rect = new Vector4(top.X - 3, top.Y - 3, end.X + 3, end.Y + 3);
        }
        if (previous == rect)
            return;
        _shader!.SetParameter(name, rect);
        previous = rect;
    }

    protected override void RenderChildOverride(ref ControlRenderArguments args, int childIndex, Vector2i position)
    {
        if (_content is OutputPanel { EntryCount: 0 })
            base.RenderChildOverride(ref args, childIndex, position);
    }

    protected override void ExitedTree()
    {
        _texture?.Dispose();
        _texture = null;
        _shader?.Dispose();
        _shader = null;
        _lastScroll = _lastButton = null;
        base.ExitedTree();
    }
}
