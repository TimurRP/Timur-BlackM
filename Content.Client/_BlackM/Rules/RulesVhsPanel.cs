using System.Numerics;
using Content.Client._BlackM.Lobby.Terminal;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.Rules;

internal sealed class RulesVhsPanel : Control
{
    private static readonly ProtoId<ShaderPrototype> Effect = "RulesMonochromeVhs";

    private readonly Control _content;
    private readonly Func<bool> _enabled;
    private IRenderTexture? _texture;
    private ShaderInstance? _shader;
    private bool _captured;
    private bool _unavailable;

    public RulesVhsPanel(Control content, Func<bool> enabled)
    {
        _content = content;
        _enabled = enabled;
        HorizontalExpand = content.HorizontalExpand;
        VerticalExpand = content.VerticalExpand;
        MouseFilter = MouseFilterMode.Ignore;
        RectClipContent = true;
        AddChild(content);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _content.Measure(availableSize);
        return _content.DesiredSize;
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        _content.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));
        return finalSize;
    }

    protected override void Draw(IRenderHandle handle)
    {
        _captured = false;
        var screen = handle.DrawingHandleScreen;
        if (!_enabled() || !_content.Visible || screen.Modulate.A < 0.999f ||
            PixelWidth <= 0 || PixelHeight <= 0 || !TryPrepare())
            return;

        var tint = screen.Modulate;
        handle.RenderInRenderTarget(_texture!, () =>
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
        }, LobbyPalette.Panel);

        var previousShader = screen.GetShader();
        try
        {
            screen.UseShader(_shader);
            screen.DrawTextureRect(_texture!.Texture, PixelSizeBox);
            _captured = true;
        }
        finally
        {
            screen.UseShader(previousShader);
        }
    }

    private bool TryPrepare()
    {
        if (_unavailable)
            return false;

        try
        {
            if (_shader == null)
            {
                if (!IoCManager.Resolve<IPrototypeManager>().TryIndex(Effect, out var prototype))
                {
                    _unavailable = true;
                    return false;
                }

                _shader = prototype.InstanceUnique();
            }

            if (_texture?.Size != PixelSize)
            {
                _texture?.Dispose();
                _texture = null;
                _texture = IoCManager.Resolve<IClyde>().CreateRenderTarget(PixelSize,
                    new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb),
                    new TextureSampleParameters { Filter = true }, name: "rules-reading-vhs");
            }

            return true;
        }
        catch (Exception exception)
        {
            _unavailable = true;
            ReleaseResources();
            UserInterfaceManager.ControlSawmill.Warning($"Rules VHS unavailable: {exception.Message}");
            return false;
        }
    }

    protected override void RenderChildOverride(ref ControlRenderArguments args, int childIndex, Vector2i position)
    {
        if (!_captured || GetChild(childIndex) != _content)
            base.RenderChildOverride(ref args, childIndex, position);
    }

    private void ReleaseResources()
    {
        _texture?.Dispose();
        _texture = null;
        _shader?.Dispose();
        _shader = null;
    }

    protected override void ExitedTree()
    {
        ReleaseResources();
        _captured = false;
        _unavailable = false;
        base.ExitedTree();
    }
}
