using System.Numerics;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.IdentityManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.Chat.UI;

public abstract partial class SpeechBubble
{
    private static readonly Color BlackMWhisperColor = Color.FromHex("#888888");
    private static readonly Color BlackMYellColor = Color.FromHex("#d85b58");
    private static readonly Color BlackMLoocColor = Color.FromHex("#70bfff");
    private static readonly Color BlackMEmoteColor = Color.FromHex("#d98ab5");

    private BlackMSpeechBubbleText? _blackMText;
    private BlackMSpeechBubbleTyping? _blackMTyping;
    private Control? _blackMBubbleRoot;
    private TimeSpan _blackMSpawnTime;
    private float _blackMScale;
    private float _blackMElapsed;
    private bool _blackMShake;
    private bool _blackMFadingNow;
    private float _blackMShakeTime = 0.04f;
    private Vector2 _blackMShakeOffset;

    protected Control BuildBlackMText(ChatMessage message, string style, Color? fontColor, bool spoken)
    {
        var whisper = style == "whisperBox";
        var looc = style == "loocBox";
        var emote = style == "emoteBox";
        var markup = SharedChatSystem.GetStringInsideTag(message, "BubbleContent");
        var (text, bold, phraseColor) = looc ? ($"LOOC: {message.Message}", false, (Color?) null)
            : emote && markup.Length == 0 ? (message.Message.Trim(), false, ParseBlackMMarkup(message.WrappedMessage).Color)
            : markup.Length == 0 ? (message.Message.Trim(), false, null)
            : ParseBlackMMarkup(markup);
        var animate = spoken && !whisper && !looc && !emote && text.Length > 0;
        var yell = animate && bold;

        if (emote && !text.StartsWith('*'))
            text = $"*{text}*";
        else if (whisper)
            text = $"...{text}...";

        var size = whisper ? 11 : yell ? 17 : 13;
        var color = phraseColor ?? (whisper ? BlackMWhisperColor
            : yell ? BlackMYellColor
            : looc ? BlackMLoocColor
            : emote ? BlackMEmoteColor
            : fontColor ?? GetBlackMSpeakerColor(message));
        if (whisper)
            color = color.WithAlpha(color.A * 0.95f);
        var outline = Color.Black.WithAlpha(whisper ? 0.76f : 1f);

        _blackMText = new BlackMSpeechBubbleText(text, size, color, outline, SpeechMaxWidth, !animate)
        {
            Modulate = Color.White.WithAlpha(ConfigManager.GetCVar(CCVars.SpeechBubbleTextOpacity)),
        };

        if (animate)
        {
            _blackMTyping = new BlackMSpeechBubbleTyping(_blackMText.Text);
            _blackMShake = yell;
        }

        return _blackMText;
    }

    internal static (string Text, bool Bold, Color? Color) ParseBlackMMarkup(string markup)
    {
        var parsed = FormattedMessage.FromMarkupPermissive(markup);
        var bold = false;
        Color? color = null;
        foreach (var node in parsed.Nodes)
        {
            if (node.Closing)
                continue;

            bold |= node.Name is "bold" or "bolditalic";
            if (color == null && node.Name == "color" && node.Value.TryGetColor(out var parsedColor))
                color = parsedColor;
        }
        return (parsed.ToString().Trim(), bold, color);
    }

    private Color GetBlackMSpeakerColor(ChatMessage message)
    {
        if (!ConfigManager.GetCVar(CCVars.ChatEnableColorName))
            return Color.White;

        var header = SharedChatSystem.GetStringInsideTag(message, "BubbleHeader");
        var name = FormattedMessage.RemoveMarkupPermissive(header).Trim();
        if (name.Length == 0)
            name = EntityManager.HasComponent<MetaDataComponent>(SenderEntity)
                ? Identity.Name(SenderEntity, EntityManager)
                : string.Empty;

        var hash = 2166136261u;
        foreach (var character in name)
            hash = unchecked((hash ^ character) * 16777619u);

        // Mix the name hash before selecting hue, saturation and lightness.
        unchecked
        {
            hash = (hash ^ (hash >> 16)) * 0x85ebca6bu;
            hash = (hash ^ (hash >> 13)) * 0xc2b2ae35u;
            hash ^= hash >> 16;
        }
        var saturation = 0.55f + (hash >> 9) % 4 * 0.1f;
        var lightness = 0.62f + (hash >> 13) % 3 * 0.06f;
        return Color.FromHsl(new Vector4((hash % 360) / 360f, saturation, lightness, 1f));
    }

    private void UpdateBlackMText(FrameEventArgs args)
    {
        if (_blackMBubbleRoot != null && MathF.Abs(_blackMScale - UIScale) > 0.001f)
        {
            _blackMScale = UIScale;
            _blackMText?.InvalidateLines();
            _blackMBubbleRoot.InvalidateMeasure();
            _blackMBubbleRoot.Measure(Vector2Helpers.Infinity);
            ContentSize = _blackMBubbleRoot.DesiredSize;
        }

        if (_blackMTyping is not { } typing || _blackMText is not { } text)
            return;

        _blackMElapsed += args.DeltaSeconds;
        text.SetRevealed(typing.RevealedAt(_blackMElapsed));
        if (_blackMElapsed >= typing.Duration)
            _blackMTyping = null;
    }

    private float BlackMFadeIn()
    {
        return Math.Clamp((float) (_timing.RealTime - _blackMSpawnTime).TotalSeconds / 0.12f, 0f, 1f);
    }

    private void ApplyBlackMShake(float delta)
    {
        if (!_blackMShake)
            return;

        _blackMShakeTime += delta;
        if (_blackMShakeTime >= 0.04f)
        {
            _blackMShakeTime %= 0.04f;
            _blackMShakeOffset = new Vector2(Random.Shared.NextSingle() - 0.5f, Random.Shared.NextSingle() - 0.5f) * 3f;
        }

        var intensity = ConfigManager.GetCVar(CCVars.ScreenShakeIntensity);
        if (intensity > 0f)
            LayoutContainer.SetPosition(this, Position + _blackMShakeOffset * intensity);
    }
}

