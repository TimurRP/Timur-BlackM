using Content.Shared.Chat;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.Chat.UI
{
    public abstract partial class SpeechBubble : BaseBubble
    {
        [Dependency] private IGameTiming _timing = default!;

        public enum SpeechType : byte
        {
            Emote,
            Say,
            Whisper,
            Looc
        }

        /// <summary>
        ///     The total time a speech bubble stays on screen.
        /// </summary>
        private static readonly TimeSpan TotalTime = TimeSpan.FromSeconds(4);

        /// <summary>
        ///     The amount of time at the end of the bubble's life at which it starts fading.
        /// </summary>
        private static readonly TimeSpan FadeTime = TimeSpan.FromSeconds(0.25f);

        /// <summary>
        ///     The default maximum width for speech bubbles.
        /// </summary>
        public const float SpeechMaxWidth = 256;

        /// <summary>
        /// The time at which this bubble will die.
        /// </summary>
        private TimeSpan _deathTime;

        // man down
        public event Action<EntityUid, SpeechBubble>? OnDied;

        public static SpeechBubble CreateSpeechBubble(SpeechType type, ChatMessage message, EntityUid senderEntity)
        {
            switch (type)
            {
                case SpeechType.Emote:
                    return new TextSpeechBubble(message, senderEntity, "emoteBox");

                case SpeechType.Say:
                    return new FancyTextSpeechBubble(message, senderEntity, "sayBox");

                case SpeechType.Whisper:
                    return new FancyTextSpeechBubble(message, senderEntity, "whisperBox");

                case SpeechType.Looc:
                    return new TextSpeechBubble(message, senderEntity, "loocBox"); // BlackM: dedicated LOOC text style

                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        public SpeechBubble(ChatMessage message, EntityUid senderEntity, string speechStyleClass, Color? fontColor = null)
            : base(senderEntity)
        {
            IoCManager.InjectDependencies(this);

            var bubble = BuildBubble(message, speechStyleClass, fontColor);

            // BlackM
            var container = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
            var icon = new TextureRect
            {
                MinSize = new(20, 20), MaxSize = new(20, 20), Stretch = TextureRect.StretchMode.KeepAspectCentered,
                VerticalAlignment = VAlignment.Center, Visible = false
            };
            container.AddChild(icon);
            container.AddChild(bubble);
            AddChild(container);
            void SetIcon(Texture texture)
            {
                if (Disposed) return;
                icon.Texture = texture;
                icon.Visible = true;
                container.Measure(Vector2Helpers.Infinity);
                ContentSize = container.DesiredSize;
            }
            var texture = Content.Client._BlackM.PhraseWheel.PhraseWheelIconRegistry.TryTake(senderEntity, _timing.CurTime, SetIcon);
            if (texture != null) SetIcon(texture);
            ForceRunStyleUpdate();
            container.Measure(Vector2Helpers.Infinity);
            ContentSize = container.DesiredSize;
            VerticalOffsetAchieved = -ContentSize.Y;

            // BlackM start: measure the animated text and let it finish before the normal dwell time.
            _blackMBubbleRoot = container;
            _blackMScale = UIScale;
            _blackMSpawnTime = _timing.RealTime;
            _deathTime = _blackMSpawnTime + TotalTime + TimeSpan.FromSeconds(_blackMTyping?.Duration ?? 0f);
            // BlackM end
            // BlackM
            void Hold(TimeSpan duration)
            {
                if (!Disposed && !_blackMFadingNow && _timing.RealTime + duration + FadeTime > _deathTime) // BlackM: do not revive a fading bubble
                    _deathTime = _timing.RealTime + duration + FadeTime;
            }
            if (Content.Client._BlackM.PhraseWheel.PhraseWheelIconRegistry.TryTakeSoundDuration(senderEntity, _timing.CurTime, Hold) is { } duration)
                Hold(duration);
        }

        protected abstract Control BuildBubble(ChatMessage message, string speechStyleClass, Color? fontColor = null);

        protected override void FrameUpdate(FrameEventArgs args)
        {
            base.FrameUpdate(args);

            var timeLeft = (float)(_deathTime - _timing.RealTime).TotalSeconds;
            if (EntityManager.Deleted(SenderEntity) || timeLeft <= 0)
            {
                // Timer spawn to prevent concurrent modification exception.
                Timer.Spawn(0, Die);
                return;
            }

            UpdateBlackMText(args); // BlackM
            UpdateBubblePosition(args);

            // BlackM start: respect BaseBubble's hidden state and layer animation over its layout.
            if (!EntityManager.TryGetComponent<TransformComponent>(SenderEntity, out var transform) ||
                transform.MapID != EyeManager.CurrentEye.Position.MapId)
                return;

            ApplyBlackMShake(args.DeltaSeconds);
            var fadeIn = BlackMFadeIn();
            // BlackM end

            if (timeLeft <= FadeTime.TotalSeconds)
            {
                // Update alpha if we're fading.
                Modulate = Color.White.WithAlpha(fadeIn * timeLeft / (float)FadeTime.TotalSeconds); // BlackM
            }
            else
            {
                // Make opaque otherwise, because it might have been hidden before
                Modulate = Color.White.WithAlpha(fadeIn); // BlackM
            }
        }

        private void Die()
        {
            if (Disposed)
            {
                return;
            }

            OnDied?.Invoke(SenderEntity, this);
        }

        /// <summary>
        ///     Causes the speech bubble to start fading IMMEDIATELY.
        /// </summary>
        public void FadeNow()
        {
            // BlackM start: complete the reveal and prevent delayed phrase-wheel audio from extending the fade.
            _blackMFadingNow = true;
            if (_blackMTyping != null && _blackMText is { } text)
                text.SetRevealed(text.TotalLength);
            _blackMTyping = null;
            // BlackM end

            if (_deathTime > _timing.RealTime)
            {
                _deathTime = _timing.RealTime + FadeTime;
            }
        }
    }

    public sealed class TextSpeechBubble : SpeechBubble
    {
        public TextSpeechBubble(ChatMessage message, EntityUid senderEntity, string speechStyleClass, Color? fontColor = null)
            : base(message, senderEntity, speechStyleClass, fontColor)
        {
        }

        protected override Control BuildBubble(ChatMessage message, string speechStyleClass, Color? fontColor = null)
        {
            return BuildBlackMText(message, speechStyleClass, fontColor, spoken: false); // BlackM: no background panel
        }
    }

    public sealed class FancyTextSpeechBubble : SpeechBubble
    {

        public FancyTextSpeechBubble(ChatMessage message, EntityUid senderEntity, string speechStyleClass, Color? fontColor = null)
            : base(message, senderEntity, speechStyleClass, fontColor)
        {
        }

        protected override Control BuildBubble(ChatMessage message, string speechStyleClass, Color? fontColor = null)
        {
            return BuildBlackMText(message, speechStyleClass, fontColor, spoken: true); // BlackM: no header or background panel
        }
    }
}
