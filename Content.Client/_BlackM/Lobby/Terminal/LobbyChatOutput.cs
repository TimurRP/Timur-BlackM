using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.Lobby.Terminal;

public sealed class LobbyChatOutput : OutputPanel
{
    private static readonly ProtoId<ShaderPrototype> VhsShader = "BlackMLobbyChatVhs";

    private IRenderTexture? _textTexture;
    private ShaderInstance? _shader;

    internal void EnableVhs()
    {
        _shader = IoCManager.Resolve<IPrototypeManager>().Index(VhsShader).Instance();
        StyleBoxOverride = new StyleBoxEmpty();
    }

    protected override void Draw(IRenderHandle renderHandle)
    {
        var screen = renderHandle.DrawingHandleScreen;
        if (_shader == null || EntryCount == 0 || PixelWidth <= 0 || PixelHeight <= 0)
        {
            base.Draw(screen);
            return;
        }

        if (_textTexture?.Size != PixelSize)
        {
            _textTexture?.Dispose();
            _textTexture = IoCManager.Resolve<IClyde>().CreateRenderTarget(PixelSize,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb),
                new TextureSampleParameters { Filter = true }, name: "lobby-chat-text");
        }

        var modulate = screen.Modulate;
        renderHandle.RenderInRenderTarget(_textTexture, () =>
        {
            screen.Modulate = Color.White;
            screen.SetTransform(Matrix3x2.Identity);
            renderHandle.SetScissor(null);
            try
            {
                base.Draw(screen);
            }
            finally
            {
                screen.Modulate = modulate;
            }
        }, Color.Black.WithAlpha(0f));

        screen.UseShader(_shader);
        screen.DrawTextureRect(_textTexture.Texture, PixelSizeBox);
        screen.UseShader(null);
    }

    protected override void ExitedTree()
    {
        _textTexture?.Dispose();
        _textTexture = null;
        base.ExitedTree();
    }
}
