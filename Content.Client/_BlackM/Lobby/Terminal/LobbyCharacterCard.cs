using System.Numerics;
using Content.Client.Lobby.UI.ProfileEditorControls;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Lobby.Terminal;

public sealed class LobbyCharacterCard : Control
{
    private static readonly ProtoId<ShaderPrototype> VhsShader = "BlackMLobbyPortraitVhs";
    private static readonly Color Backdrop = Color.FromHex("#0B0B0B");
    private static readonly Color Stripe = Color.FromHex("#E8E8E8");
    private static readonly Color GivenNameInk = Color.FromHex("#333333");

    private readonly IClyde _clyde = IoCManager.Resolve<IClyde>();
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly Font _font = new LobbyTypography(IoCManager.Resolve<IResourceCache>()).Action;
    private readonly ShaderInstance _shader = IoCManager.Resolve<IPrototypeManager>().Index(VhsShader).Instance();

    private IRenderTexture? _cardTexture;
    private TimeSpan _nextCapture;
    private string _surname = string.Empty;
    private string _givenName = string.Empty;

    internal ProfilePreviewSpriteView Portrait { get; set; } = default!;

    internal void SetName(string? name)
    {
        var words = name?.Trim().ToUpperInvariant() ?? string.Empty;
        var space = words.AsSpan().LastIndexOfAny(' ', '\t');
        _surname = words[(space + 1)..];
        _givenName = space < 0 ? string.Empty : words[..space].TrimEnd();
        _nextCapture = TimeSpan.Zero;
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var width = float.IsFinite(availableSize.X) ? availableSize.X : 190f;
        var height = width * (400f / 430f);
        base.MeasureOverride(new Vector2(width, height));
        return new Vector2(width, height);
    }

    protected override void RenderChildOverride(ref ControlRenderArguments args, int childIndex, Vector2i position)
    {
        if (GetChild(childIndex) != Portrait)
            base.RenderChildOverride(ref args, childIndex, position);
    }

    protected override void Draw(IRenderHandle renderHandle)
    {
        if (PixelWidth <= 0 || PixelHeight <= 0)
            return;

        var screen = renderHandle.DrawingHandleScreen;
        if (Portrait is { Visible: true, Sprite: { Deleted: false } sprite })
        {
            if (_cardTexture?.Size != PixelSize)
            {
                _cardTexture?.Dispose();
                _cardTexture = _clyde.CreateRenderTarget(PixelSize,
                    new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb), name: "lobby-character-card");
                _nextCapture = TimeSpan.Zero;
            }

            if (_timing.RealTime >= _nextCapture)
            {
                _entities.System<SpriteSystem>().ForceUpdate(Portrait.PreviewDummy);
                renderHandle.RenderInRenderTarget(_cardTexture,
                    () => DrawCard(renderHandle, sprite), Backdrop);
                _nextCapture = _timing.RealTime + TimeSpan.FromSeconds(1d / 12d);
            }

            screen.UseShader(_shader);
            screen.DrawTextureRect(_cardTexture.Texture, PixelSizeBox);
            screen.UseShader(null);
        }
        else
        {
            screen.DrawRect(PixelSizeBox, Backdrop);
        }

        screen.DrawRect(PixelSizeBox, LobbyPalette.Border, false);
    }

    private void DrawCard(IRenderHandle renderHandle, SpriteComponent sprite)
    {
        var screen = renderHandle.DrawingHandleScreen;
        var modulate = screen.Modulate;
        screen.Modulate = Color.White;
        screen.SetTransform(Matrix3x2.Identity);
        renderHandle.SetScissor(null);
        try
        {
            screen.DrawRect(new UIBox2(0, 0, MathF.Round(PixelWidth * 0.3f), PixelHeight), Stripe);

            renderHandle.SetScissor(new UIBox2i((int) (PixelWidth * 0.275f), 0, PixelWidth, PixelHeight));
            var scale = MathF.Max(1f, MathF.Round(PixelHeight / 20f));
            var offset = sprite.Offset * new Vector2(1, -1) * (EyeManager.PixelsPerMeter * scale);
            var anchor = new Vector2(MathF.Round(PixelWidth * 0.64f), MathF.Round(PixelHeight * 0.83f));
            renderHandle.DrawEntity(Portrait.PreviewDummy, anchor - offset, new Vector2(scale), Angle.Zero,
                overrideDirection: Direction.South, sprite: sprite);
            renderHandle.SetScissor(null);

            DrawName(screen, _surname, PixelWidth * 0.113f, PixelHeight / 102f, Color.Black);
            DrawName(screen, _givenName, PixelWidth * 0.226f, PixelHeight / 245f, GivenNameInk);
        }
        finally
        {
            screen.Modulate = modulate;
        }
    }

    private void DrawName(DrawingHandleScreen screen, string name, float x, float scale, Color ink)
    {
        if (name.Length == 0)
            return;

        var width = screen.GetDimensions(_font, name, scale).X;
        var maxWidth = PixelHeight * 0.86f;
        if (width > maxWidth)
            scale *= maxWidth / width;

        var origin = new Vector2(x, PixelHeight * 0.945f);
        screen.SetTransform(Matrix3x2.CreateRotation(-MathF.PI / 2f) * Matrix3x2.CreateTranslation(origin));
        screen.DrawString(_font, new Vector2(0f, -_font.GetLineHeight(scale) / 2f), name, scale, ink);
    }

    protected override void ExitedTree()
    {
        _cardTexture?.Dispose();
        _cardTexture = null;
        base.ExitedTree();
    }
}
