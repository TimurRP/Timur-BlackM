using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Lobby.Terminal;

public sealed class LobbySocialArea : Container
{
    private const float TokenSize = 62f;
    private const float DragThreshold = 5f;
    private const float MaximumThrowSpeed = 1550f;
    private const float Gravity = 1050f;
    private const float WallRestitution = 0.86f;
    private const float FloorRestitution = 0.82f;
    private const float ContactRestitution = 0.78f;
    private const float MinimumBounceSpeed = 85f;
    private const float MaxPhysicsStep = 1f / 120f;

    private static readonly ProtoId<ShaderPrototype> HighlightShader = "BlackMLobbySocialHighlight";
    private readonly Token _discord;
    private readonly Token _boosty;
    private Token? _held;
    private float _tokenSize;
    private Vector2 _pressPointer;
    private Vector2 _lastPointer;
    private Vector2 _grabOffset;

    public LobbySocialArea()
    {
        MouseFilter = MouseFilterMode.Ignore;
        RectClipContent = true;
        _discord = AddToken("DiscordButton", "Discord", "lobby-discord.svg.png", "https://discord.gg/8bvmPnkTPM", 48f);
        _boosty = AddToken("BoostyIconButton", "Boosty", "lobby-boosty.svg.png", "https://boosty.to/timurrp", 58f);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var size = MathF.Min(TokenSize, MathF.Min(availableSize.X / 2f, availableSize.Y));
        var tokenSize = new Vector2(MathF.Max(0f, size));
        _discord.Button.Measure(tokenSize);
        _boosty.Button.Measure(tokenSize);
        return new Vector2(tokenSize.X * 2f, tokenSize.Y);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var size = MathF.Min(TokenSize, MathF.Min(finalSize.X / 2f, finalSize.Y));
        if (_tokenSize == 0f)
        {
            var middle = finalSize * 0.5f - new Vector2(0f, size / 2f);
            var gap = Math.Clamp((finalSize.X - size * 2f) / 6f, 0f, 40f);
            _discord.Position = middle - new Vector2(size + gap / 2f, 0f);
            _boosty.Position = middle + new Vector2(gap / 2f, 0f);
        }

        _tokenSize = size;
        var bounds = Vector2.Max(Vector2.Zero, finalSize - new Vector2(size));
        ArrangeToken(_discord, bounds);
        ArrangeToken(_boosty, bounds);
        return finalSize;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var elapsed = MathF.Min(args.DeltaSeconds, 0.08f);
        if (elapsed <= 0f || _tokenSize <= 0f)
            return;

        var discordPosition = _discord.Position;
        var boostyPosition = _boosty.Position;
        if (_held != null)
        {
            if (UserInterfaceManager.ControlFocused == _held.Button)
                MoveHeld(UserInterfaceManager.MousePositionScaled.Position - GlobalPosition, elapsed);
            else
                CancelGrab();
        }

        var bounds = Bounds;
        var steps = (int) MathF.Ceiling(elapsed / MaxPhysicsStep);
        var step = elapsed / steps;
        for (var i = 0; i < steps; i++)
        {
            Advance(_discord, step, bounds);
            Advance(_boosty, step, bounds);
            ResolveContact(bounds);
        }

        UpdateHighlight(_discord, elapsed);
        UpdateHighlight(_boosty, elapsed);
        if (_discord.Position != discordPosition || _boosty.Position != boostyPosition)
            InvalidateArrange();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        var prototype = IoCManager.Resolve<IPrototypeManager>().Index(HighlightShader);
        _discord.Icon.ShaderOverride = prototype.InstanceUnique();
        var boostyHighlight = prototype.InstanceUnique();
        boostyHighlight.SetParameter("phase", 0.4f);
        _boosty.Icon.ShaderOverride = boostyHighlight;
    }

    private void UpdateHighlight(Token token, float elapsed)
    {
        var motion = 0.7f * MathF.Min(token.Velocity.Length() / 850f, 1f);
        var target = token == _held ? 1f : MathF.Max(token.Button.IsHovered ? 0.7f : 0f, motion);
        var strength = MathHelper.Lerp(token.Highlight, target, 1f - MathF.Exp(-16f * elapsed));
        if (target == 0f && strength < 0.001f)
            strength = 0f;
        if (strength == token.Highlight)
            return;

        token.Highlight = strength;
        token.Icon.ShaderOverride?.SetParameter("strength", strength);
    }

    protected override void ExitedTree()
    {
        CancelGrab();
        ClearHighlight(_discord);
        ClearHighlight(_boosty);
        base.ExitedTree();
    }

    private static void ClearHighlight(Token token)
    {
        token.Icon.ShaderOverride?.Dispose();
        token.Icon.ShaderOverride = null;
        token.Highlight = 0f;
    }

    private Token AddToken(string name, string service, string icon, string url, float iconSize)
    {
        var button = new Button
        {
            Name = name,
            ToolTip = Loc.GetString("blackm-lobby-drag-link", ("service", service)),
            DefaultCursorShape = CursorShape.Hand,
            StyleBoxOverride = new StyleBoxEmpty(),
            ModulateSelfOverride = Color.White,
        };
        button.Label.Visible = false;
        var texture = new TextureRect
        {
            TexturePath = "/Textures/_BlackM/Interface/Icons/" + icon,
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            SetSize = new Vector2(iconSize),
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore,
        };
        button.AddChild(texture);
        AddChild(button);

        var token = new Token(button, texture);
        button.OnButtonDown += args =>
        {
            if (_held != null)
                CancelGrab();

            _held = token;
            _pressPointer = _lastPointer = (args.Event.PointerLocation.Position - GlobalPixelPosition) / UIScale;
            _grabOffset = _pressPointer - token.Position;
            token.Velocity = Vector2.Zero;
            token.Dragged = false;
            button.SetPositionInParent(ChildCount - 1);
        };
        button.OnButtonUp += args =>
        {
            if (_held != token)
                return;

            var pointer = (args.Event.PointerLocation.Position - GlobalPixelPosition) / UIScale;
            if (pointer != _lastPointer)
                MoveHeld(pointer, 1f / 60f);
            _held = null;
            InvalidateArrange();
        };
        button.OnPressed += _ =>
        {
            if (!token.Dragged)
                IoCManager.Resolve<IUriOpener>().OpenUri(url);
        };
        return token;
    }

    private void CancelGrab()
    {
        if (_held == null)
            return;

        _held.Dragged = true;
        _held.Velocity = Vector2.Zero;
        _held = null;
    }

    private void MoveHeld(Vector2 pointer, float elapsed)
    {
        var token = _held!;
        _lastPointer = pointer;
        if (!token.Dragged && Vector2.DistanceSquared(pointer, _pressPointer) < DragThreshold * DragThreshold)
            return;

        token.Dragged = true;
        var next = Vector2.Clamp(pointer - _grabOffset, Vector2.Zero, Bounds);
        var velocity = (next - token.Position) / elapsed;
        if (velocity.LengthSquared() > MaximumThrowSpeed * MaximumThrowSpeed)
            velocity = Vector2.Normalize(velocity) * MaximumThrowSpeed;
        token.Velocity = Vector2.Lerp(token.Velocity, velocity, 1f - MathF.Exp(-38f * elapsed));
        token.Position = next;
    }

    private void Advance(Token token, float elapsed, Vector2 bounds)
    {
        if (token == _held)
            return;

        if (token.Position.Y < bounds.Y || token.Velocity.Y != 0f)
            token.Velocity.Y += Gravity * elapsed;

        var next = token.Position + token.Velocity * elapsed;
        if (bounds.X == 0f)
            token.Velocity.X = 0f;
        else if (next.X < 0f || next.X > bounds.X)
            token.Velocity.X *= -WallRestitution;

        if (bounds.Y == 0f)
            token.Velocity.Y = 0f;
        else if (next.Y >= bounds.Y && token.Velocity.Y > 0f)
        {
            token.Velocity.Y = token.Velocity.Y >= MinimumBounceSpeed ? -token.Velocity.Y * FloorRestitution : 0f;
            token.Velocity.X *= 0.91f;
        }
        else if (next.Y < 0f)
            token.Velocity.Y *= -WallRestitution;

        token.Position = Vector2.Clamp(next, Vector2.Zero, bounds);
        var onFloor = token.Position.Y == bounds.Y && token.Velocity.Y == 0f;
        token.Velocity.X *= MathF.Exp((onFloor ? -7f : -0.23f) * elapsed);
        if (onFloor && MathF.Abs(token.Velocity.X) < 4f)
            token.Velocity.X = 0f;
    }

    private void ResolveContact(Vector2 bounds)
    {
        var separation = _boosty.Position - _discord.Position;
        var distanceSquared = separation.LengthSquared();
        if (distanceSquared >= _tokenSize * _tokenSize)
            return;

        var distance = MathF.Sqrt(distanceSquared);
        var normal = distance > 0f ? separation / distance : Vector2.UnitX;
        var correction = normal * (_tokenSize - distance);
        var discordShare = _held == _discord ? 0f : _held == _boosty ? 1f : 0.5f;
        var boostyShare = 1f - discordShare;
        _discord.Position = Vector2.Clamp(_discord.Position - correction * discordShare, Vector2.Zero, bounds);
        _boosty.Position = Vector2.Clamp(_boosty.Position + correction * boostyShare, Vector2.Zero, bounds);

        var closingSpeed = Vector2.Dot(_discord.Velocity - _boosty.Velocity, normal);
        if (closingSpeed <= 0f)
            return;

        var restitution = closingSpeed >= MinimumBounceSpeed ? ContactRestitution : 0f;
        var impulse = normal * closingSpeed * (1f + restitution);
        _discord.Velocity -= impulse * discordShare;
        _boosty.Velocity += impulse * boostyShare;
    }

    private Vector2 Bounds => Vector2.Max(Vector2.Zero, Size - new Vector2(_tokenSize));

    private void ArrangeToken(Token token, Vector2 bounds)
    {
        token.Position = Vector2.Clamp(token.Position, Vector2.Zero, bounds);
        token.Button.Arrange(UIBox2.FromDimensions(token.Position, new Vector2(_tokenSize)));
    }

    private sealed class Token(Button button, TextureRect icon)
    {
        public readonly Button Button = button;
        public readonly TextureRect Icon = icon;
        public Vector2 Position;
        public Vector2 Velocity;
        public float Highlight;
        public bool Dragged;
    }
}
