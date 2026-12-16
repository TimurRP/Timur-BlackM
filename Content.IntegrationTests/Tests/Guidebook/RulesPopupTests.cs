#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._BlackM.Rules;
using Content.Client.Guidebook.Richtext;
using Content.Client.Parallax;
using Content.Client.UserInterface.Controls;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Audio.Sources;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Guidebook;

[TestOf(typeof(BlackMRulesPopup))]
public sealed class BlackMRulesPopupTests : GameTest
{
    [SidedDependency(Side.Client)] private IUserInterfaceManager _ui = null!;
    [SidedDependency(Side.Client)] private IStateManager _states = null!;
    [SidedDependency(Side.Client)] private IConfigurationManager _clientConfig = null!;
    [SidedDependency(Side.Server)] private IConfigurationManager _serverConfig = null!;

    [Test]
    public async Task PagesKeepOneCountdownAndUnlockAccept()
    {
        var seconds = _serverConfig.GetCVar(CCVars.RulesWaitTime);
        Assert.That(seconds, Is.EqualTo(75f));
        Assert.That(_serverConfig.GetCVar(CCVars.RulesFile), Is.EqualTo(BlackMRulesPopup.GuideId.Id));

        await Client.WaitAssertion(() =>
        {
            var popup = new BlackMRulesPopup(seconds);
            _ui.WindowRoot.AddChild(popup);
            try
            {
                var accept = FindButton(popup, "ui-rules-accept");
                var next = FindButton(popup, "blackm-rules-continue");
                var previous = FindButton(popup, "blackm-rules-previous");
                var acceptEvents = 0;
                popup.OnAcceptPressed += skipped =>
                {
                    Assert.That(skipped, Is.False);
                    acceptEvents++;
                };

                var parallax = popup.Children.OfType<ParallaxControl>().Single();
                Assert.That(parallax.ParallaxPrototype, Is.EqualTo("BlackM"));
                var rulesWindow = popup.Children.Single(child => child != parallax);
                Assert.That(rulesWindow.GetType(), Is.EqualTo(typeof(Control)),
                    "The full window must not paint a background behind the TV.");
                var layout = rulesWindow.Children.OfType<BoxContainer>().Single();
                Assert.That(layout.Children.OfType<PanelContainer>().Count(), Is.EqualTo(1),
                    "Only the reading column has a panel background.");
                var video = Descendants(rulesWindow).OfType<AnimatedTextureRect>().Single();
                var pane = video.Parent!;
                popup.Measure(new Vector2(1280, 720));
                popup.Arrange(UIBox2.FromDimensions(0, 0, 1280, 720));
                AssertPictureInGlass(pane, video);
                Assert.That(pane.Size.X, Is.GreaterThan(190f));
                Assert.That(pane.Size.Y, Is.GreaterThan(175f));

                popup.Measure(new Vector2(680, 720));
                popup.Arrange(UIBox2.FromDimensions(0, 0, 680, 720));
                AssertPictureInGlass(pane, video);
                var firstScroll = Descendants(rulesWindow).OfType<ScrollContainer>().Single();
                AssertPage(popup, 1, video);
                Assert.That(previous.Disabled, Is.True);
                Assert.That(accept.Disabled, Is.True);
                Click(popup, accept);
                Assert.That(acceptEvents, Is.Zero);

                Advance(popup, 30f);
                Click(popup, next);
                AssertPage(popup, 2, video);
                var nextScroll = Descendants(rulesWindow).OfType<ScrollContainer>().Single();
                Assert.That(nextScroll, Is.Not.SameAs(firstScroll));
                Assert.That(nextScroll.GetScrollValue(ignoreVisible: true), Is.EqualTo(Vector2.Zero));
                Click(popup, next);
                AssertPage(popup, 3, video);
                Assert.That(next.Disabled, Is.True);
                Click(popup, previous);
                AssertPage(popup, 2, video);

                popup.HandleClick("BlackMRule2");
                AssertPage(popup, 3, video);
                Advance(popup, 44.5f);
                Assert.That(accept.Disabled, Is.True);
                Click(popup, accept);
                Assert.That(acceptEvents, Is.Zero);

                Advance(popup, 0.5f);
                Assert.That(accept.Disabled, Is.False);
                Assert.That(Descendants(popup).OfType<ProgressBar>().Single().Value, Is.EqualTo(1f));
                Click(popup, accept);
                Assert.That(acceptEvents, Is.Zero);
                MarkWithEnter(popup);
                Click(popup, accept);
                Assert.That(acceptEvents, Is.EqualTo(1));
            }
            finally
            {
                popup.Orphan();
            }
        });
    }


    [Test]
    public async Task RulesTypographyIsScopedAndPreservesNavigation()
    {
        await Client.WaitAssertion(() =>
        {
            var popup = new BlackMRulesPopup(75f);
            _ui.WindowRoot.AddChild(popup);
            try
            {
                var cover = Descendants(popup).OfType<Document>().Single();
                Assert.That(cover.Stylesheet, Is.Not.Null);
                var links = Descendants(cover).OfType<TextLinkLabel>().Select(link => link.LinkString);
                Assert.That(links, Is.EqualTo(new[] { "BlackMRule0", "BlackMRule2" }));
                popup.HandleClick("BlackMRule2");

                var rules = Descendants(popup).OfType<Document>().Single();
                var text = Descendants(rules).OfType<RichTextLabel>().ToArray();
                var headings = text.Where(paragraph => paragraph.HasStyleClass("BlackMRulesSection")).ToArray();
                Assert.That(headings.Length, Is.GreaterThan(6));
                Assert.That(text.SelectMany(paragraph => paragraph.Nodes).Any(node =>
                    node.Name == "font" && node.Value.StringValue == "BlackMRulesEmphasis" && !node.Closing), Is.True);

                foreach (var paragraph in text)
                    paragraph.DoStyleUpdate();
                var mainText = text.First(paragraph => !paragraph.HasStyleClass("BlackMRulesSection"));
                Assert.That(mainText.TryGetStyleProperty<VectorFont>(Label.StylePropertyFont, out var body), Is.True);
                Assert.That(headings[0].TryGetStyleProperty<VectorFont>(Label.StylePropertyFont, out var header), Is.True);
                Assert.That(header!.Size, Is.GreaterThan(body!.Size));
                Assert.That(mainText.LineHeightScale, Is.GreaterThan(1f));

                foreach (var width in new[] { 1280, 680 })
                {
                    popup.Measure(new Vector2(width, 720));
                    popup.Arrange(UIBox2.FromDimensions(0, 0, width, 720));
                    var scroll = Descendants(popup).OfType<ScrollContainer>().Single();
                    Assert.That(scroll.HScrollEnabled, Is.False);
                    Assert.That(rules.Size.X, Is.LessThanOrEqualTo(scroll.Size.X));
                }
            }
            finally
            {
                popup.Orphan();
            }
        });
    }

    [Test]
    public async Task MotionCoalescesNavigationAndDefersOnlyAcceptedSceneExit()
    {
        await Client.WaitAssertion(() =>
        {
            var reducedOriginal = _clientConfig.GetCVar(CCVars.ReducedMotion);
            var originalState = _states.CurrentState.GetType();
            var scene = _ui.GetUIController<BlackMRulesSceneController>();
            var accepted = 0;
            var quits = 0;

            BlackMRulesPopup Start()
            {
                scene.Open(0f, () => quits++, ignored =>
                {
                    Assert.That(ignored, Is.False);
                    accepted++;
                    scene.Close(continueToServer: true);
                });
                return Descendants(_ui.ActiveScreen!).OfType<BlackMRulesPopup>().Single();
            }

            Control Reading(BlackMRulesPopup popup)
                => Descendants(popup).OfType<ScrollContainer>().Single().Parent!.Parent!;

            void Layout(BlackMRulesPopup popup)
            {
                popup.Measure(new Vector2(1280, 720));
                popup.Arrange(UIBox2.FromDimensions(0, 0, 1280, 720));
                var host = Reading(popup).Parent!;
                host.Arrange(UIBox2.FromDimensions(host.Position, host.Size));
            }

            try
            {
                _clientConfig.SetCVar(CCVars.ReducedMotion, false);
                var popup = Start();
                var video = Descendants(popup).OfType<AnimatedTextureRect>().Single();
                var next = FindButton(popup, "blackm-rules-continue");
                var back = FindButton(popup, "blackm-rules-previous");
                var accept = FindButton(popup, "ui-rules-accept");

                Click(popup, next);
                Layout(popup);
                Assert.That(Reading(popup).Position.X, Is.GreaterThan(0f));
                Assert.That(Reading(popup).Modulate.A, Is.LessThan(1f));
                Advance(popup, 0.11f);
                Layout(popup);
                Assert.That(Reading(popup).Modulate.A, Is.GreaterThan(0.85f));

                Click(popup, next);
                Click(popup, back);
                Layout(popup);
                AssertPage(popup, 2, video);
                Assert.That(Reading(popup).Position.X, Is.LessThan(0f));
                Advance(popup, 0.23f);
                Layout(popup);
                Assert.That(Reading(popup).Position.X, Is.EqualTo(0f));
                Assert.That(Reading(popup).Modulate.A, Is.EqualTo(1f));

                Click(popup, next);
                Assert.That(scene.DeferStateChange(typeof(DeferredRulesScreen)), Is.True);
                Click(popup, accept);
                MarkWithEnter(popup);
                Click(popup, accept);
                Click(popup, accept);
                popup.HandleClick("BlackMRule0");
                Assert.That(accepted, Is.EqualTo(1), "The acknowledgement is immediate and never doubled.");
                Assert.That(_states.CurrentState, Is.TypeOf<BlackMRulesState>());
                AssertPage(popup, 3, video);
                Advance(popup, 0.15f);
                Assert.That(_states.CurrentState, Is.TypeOf<BlackMRulesState>());
                Advance(popup, 0.18f);
                Assert.That(_states.CurrentState, Is.TypeOf<BlackMRulesState>(),
                    "The popup cannot mutate the live control tree from its own frame callback.");
                scene.FrameUpdate(new FrameEventArgs(0f));
                Assert.That(_states.CurrentState, Is.TypeOf<DeferredRulesScreen>());
                Assert.That(scene.IsOpen, Is.False);

                var disconnecting = Start();
                disconnecting.HandleClick("BlackMRule2");
                Click(disconnecting, FindButton(disconnecting, "ui-rules-accept"));
                MarkWithEnter(disconnecting);
                Click(disconnecting, FindButton(disconnecting, "blackm-rules-sign-confirm"));
                Click(disconnecting, FindButton(disconnecting, "ui-escape-quit"));
                Assert.That(quits, Is.EqualTo(1));
                scene.Close(continueToServer: false);
                Advance(disconnecting, 1f);
                Assert.That(scene.IsOpen, Is.False);
                Assert.That(_states.CurrentState, Is.TypeOf<BlackMRulesState>());
                Assert.That(accepted, Is.EqualTo(2));

                _states.RequestStateChange(originalState);
                _clientConfig.SetCVar(CCVars.ReducedMotion, true);
                var reduced = Start();
                reduced.HandleClick("BlackMRule2");
                Layout(reduced);
                Assert.That(Reading(reduced).Position.X, Is.EqualTo(0f));
                Assert.That(Reading(reduced).Modulate.A, Is.EqualTo(1f));
                Click(reduced, FindButton(reduced, "ui-rules-accept"));
                MarkWithEnter(reduced);
                Click(reduced, FindButton(reduced, "blackm-rules-sign-confirm"));
                Assert.That(accepted, Is.EqualTo(3));
                Assert.That(scene.IsOpen, Is.False, "Reduced motion skips the close effect.");
                Assert.That(_states.CurrentState.GetType(), Is.EqualTo(originalState));
            }
            finally
            {
                scene.Close(continueToServer: false);
                _clientConfig.SetCVar(CCVars.ReducedMotion, reducedOriginal);
                _states.RequestStateChange(originalState);
            }
        });
    }

    [Test]
    public async Task SignatureIsGatedPrivateAndKeyboardAccessible()
    {
        await Client.WaitAssertion(() =>
        {
            var popup = new BlackMRulesPopup(75f);
            _ui.WindowRoot.AddChild(popup);
            try
            {
                var accepted = 0;
                popup.OnAcceptPressed += _ => accepted++;
                popup.HandleClick("BlackMRule2");
                var primary = FindButton(popup, "ui-rules-accept");
                var disabledRulesStyle = (StyleBoxFlat) primary.StyleBoxOverride!;
                var advance = FindButton(popup, "blackm-rules-continue");
                Assert.That(primary.GetType(), Is.EqualTo(advance.GetType()));
                Assert.That(primary.Label.FontOverride, Is.SameAs(advance.Label.FontOverride));
                Click(popup, primary);
                Assert.That(Descendants(popup).Any(child => child.GetType().Name == "BlackMRulesSignatureSheet"), Is.False);

                Advance(popup, 75f);
                var readyRulesStyle = (StyleBoxFlat) primary.StyleBoxOverride!;
                var readyRulesText = primary.Label.FontColorOverride;
                primary.Pressed = true;
                var pressedRulesStyle = (StyleBoxFlat) primary.StyleBoxOverride!;
                primary.Pressed = false;
                Click(popup, primary);
                Assert.That(FindButton(popup, "blackm-rules-sign-confirm"), Is.SameAs(primary));
                Assert.That(((StyleBoxFlat) primary.StyleBoxOverride!).BackgroundColor, Is.EqualTo(disabledRulesStyle.BackgroundColor));
                popup.Measure(new Vector2(1280, 720));
                popup.Arrange(UIBox2.FromDimensions(0, 0, 1280, 720));
                Control Sheet() => Descendants(popup).Single(child => child.GetType().Name == "BlackMRulesSignatureSheet");
                var ink = Descendants(Sheet()).Single(child => child.GetType().Name == "SignatureInk");

                Assert.That(popup.Children.OfType<ParallaxControl>().Single().ParallaxPrototype, Is.EqualTo("BlackM"));
                var readingPanel = Descendants(popup).OfType<PanelContainer>().First();
                Assert.That(((StyleBoxFlat) readingPanel.PanelOverride!).BackgroundColor,
                    Is.EqualTo(Color.FromHex("#1B1C23")),
                    "The signature paper has its dark backing; the surrounding scene still uses parallax.");

                Assert.That(Descendants(Sheet()).OfType<Button>(), Is.Empty,
                    "No action buttons are shown on the paper.");
                foreach (var width in new[] { 680, 1280 })
                {
                    popup.Measure(new Vector2(width, 720));
                    popup.Arrange(UIBox2.FromDimensions(0, 0, width, 720));
                    Assert.That(primary.Size.Y, Is.EqualTo(50f).Within(1f));
                    Assert.That(primary.Label.Size.X, Is.GreaterThan(180f));
                    Assert.That(ink.Size.Y, Is.GreaterThan(42f));
                    Assert.That(ink.Position.X + ink.Size.X, Is.LessThanOrEqualTo(ink.Parent!.Size.X));
                    Assert.That(ink.Position.Y + ink.Size.Y, Is.LessThanOrEqualTo(ink.Parent!.Size.Y));
                }

                Assert.That(primary.Disabled, Is.True);
                Click(popup, primary);
                Assert.That(accepted, Is.Zero);
                Assert.That(ink.Size.X, Is.GreaterThan(60f));
                Assert.That(ink.RectClipContent, Is.True);
                SendKey(ink, EngineKeyFunctions.UIClick, BoundKeyState.Down, ink.Size * 0.42f);
                SendKey(ink, EngineKeyFunctions.UIClick, BoundKeyState.Up, ink.Size * 0.57f);
                Assert.That(primary.Disabled, Is.False, "A pointer stroke enables signing but does not submit.");
                var readySignStyle = (StyleBoxFlat) primary.StyleBoxOverride!;
                Assert.That(readySignStyle.BackgroundColor, Is.EqualTo(readyRulesStyle.BackgroundColor));
                Assert.That(readySignStyle.BorderThickness, Is.EqualTo(readyRulesStyle.BorderThickness));
                Assert.That(readySignStyle.ContentMarginLeftOverride, Is.EqualTo(readyRulesStyle.ContentMarginLeftOverride));
                Assert.That(primary.Label.FontColorOverride, Is.EqualTo(readyRulesText));
                primary.Pressed = true;
                Assert.That(((StyleBoxFlat) primary.StyleBoxOverride!).BackgroundColor, Is.EqualTo(pressedRulesStyle.BackgroundColor));
                primary.Pressed = false;
                Assert.That(accepted, Is.Zero);


                Click(popup, FindButton(popup, "blackm-rules-previous"));
                Assert.That(accepted, Is.Zero);
                Assert.That(((StyleBoxFlat) readingPanel.PanelOverride!).BackgroundColor.A, Is.EqualTo(1f),
                    "Back keeps the same dark reading surface.");
                Click(popup, primary);
                Assert.That(primary.Disabled, Is.True, "The abandoned mark was not restored.");
                var paper = Sheet();

                SendKey(paper, EngineKeyFunctions.TextSubmit, BoundKeyState.Down, Vector2.Zero);
                SendKey(paper, EngineKeyFunctions.TextSubmit, BoundKeyState.Up, Vector2.Zero);
                Assert.That(primary.Disabled, Is.False);
                Assert.That(accepted, Is.Zero, "Enter initially adds a mark without submitting it.");
                SendKey(paper, EngineKeyFunctions.TextSubmit, BoundKeyState.Down, Vector2.Zero);
                SendKey(paper, EngineKeyFunctions.TextSubmit, BoundKeyState.Up, Vector2.Zero);
                Assert.That(accepted, Is.EqualTo(1));
                Click(popup, primary);
                Assert.That(accepted, Is.EqualTo(1));
            }
            finally
            {
                popup.Orphan();
            }
        });
    }

    private static void MarkWithEnter(BlackMRulesPopup popup)
    {
        var paper = Descendants(popup).Single(child => child.GetType().Name == "BlackMRulesSignatureSheet");
        SendKey(paper, EngineKeyFunctions.TextSubmit, BoundKeyState.Down, Vector2.Zero);
        SendKey(paper, EngineKeyFunctions.TextSubmit, BoundKeyState.Up, Vector2.Zero);
    }

    private static void SendKey(Control control, BoundKeyFunction function, BoundKeyState state, Vector2 relative)
    {
        var pixel = relative * control.UIScale;
        var screen = new ScreenCoordinates((Vector2) control.GlobalPixelPosition + pixel, WindowId.Invalid);
        var ev = new GUIBoundKeyEventArgs(function, state, screen, true, relative, pixel);
        var method = state == BoundKeyState.Down ? "KeyBindDown" : "KeyBindUp";
        control.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(control, [ev]);
    }

    [Test]
    public async Task AdmissionStateResumesTheRequestedScreen()
    {
        await Client.WaitAssertion(() =>
        {
            var original = _states.CurrentState.GetType();
            var scene = _ui.GetUIController<BlackMRulesSceneController>();

            try
            {
                scene.Open(75f, () => { }, _ => { });
                Assert.That(_states.CurrentState, Is.TypeOf<BlackMRulesState>());
                Assert.That(_ui.ActiveScreen, Is.TypeOf<BlackMRulesScreen>());

                Assert.That(scene.DeferStateChange(typeof(DeferredRulesScreen)), Is.True);
                Assert.That(_states.CurrentState, Is.TypeOf<BlackMRulesState>());
                scene.Close(continueToServer: true);
                Assert.That(_states.CurrentState, Is.TypeOf<DeferredRulesScreen>());
                Assert.That(scene.IsOpen, Is.False);

                scene.Open(75f, () => { }, _ => { });
                Assert.That(scene.DeferStateChange(original), Is.True);
                scene.Close(continueToServer: false);
                Assert.That(scene.IsOpen, Is.False);
                Assert.That(_states.CurrentState, Is.TypeOf<BlackMRulesState>(),
                    "Disconnect cleanup leaves navigation to the engine instead of restoring an old game screen.");
            }
            finally
            {
                scene.Close(continueToServer: false);
                _states.RequestStateChange(original);
            }
        });
    }

    [Test]
    [NonParallelizable]
    public async Task RulesMusicFollowsSceneAndClientMusicSettings()
    {
        await Client.WaitAssertion(() =>
        {
            var originalState = _states.CurrentState.GetType();
            var scene = _ui.GetUIController<BlackMRulesSceneController>();
            var musicField = typeof(BlackMRulesSceneController).GetField("_music", BindingFlags.Instance | BindingFlags.NonPublic)!;
            IAudioSource? Source() => (IAudioSource?) musicField.GetValue(scene);
            var originalEnabled = _clientConfig.GetCVar(CCVars.LobbyMusicEnabled);
            var originalVolume = _clientConfig.GetCVar(CCVars.LobbyMusicVolume);
            try
            {
                _clientConfig.SetCVar(CCVars.LobbyMusicEnabled, true);
                _clientConfig.SetCVar(CCVars.LobbyMusicVolume, 0.5f);
                scene.Open(75f, () => { }, _ => { });
                var source = Source();
                Assert.That(source, Is.Not.Null);
                Assert.That(source!.Looping, Is.True);
                Assert.That(source.Global, Is.True);
                Assert.That(source.Playing, Is.True);
                Assert.That(source.Gain, Is.EqualTo(0.17f).Within(0.001f));
                var briefing = Descendants(_ui.ActiveScreen!).OfType<BlackMRulesPopup>().Single();
                briefing.HandleClick("BlackMRule0");
                briefing.HandleClick("BlackMRule2");
                Assert.That(Source(), Is.SameAs(source));
                _clientConfig.SetCVar(CCVars.LobbyMusicVolume, 0.25f);
                Assert.That(Source(), Is.SameAs(source));
                Assert.That(source.Gain, Is.EqualTo(0.085f).Within(0.001f));
                _clientConfig.SetCVar(CCVars.LobbyMusicEnabled, false);
                Assert.That(Source(), Is.Null);
                Assert.That(source.Playing, Is.False);
                _clientConfig.SetCVar(CCVars.LobbyMusicEnabled, true);
                Assert.That(Source()!.Playing, Is.True);
                scene.Close(continueToServer: true);
                Assert.That(Source(), Is.Null);

                scene.Open(75f, () => { }, _ => { });
                Assert.That(Source(), Is.Not.Null);
                scene.Close(continueToServer: false);
                Assert.That(Source(), Is.Null);
            }
            finally
            {
                scene.Close(continueToServer: false);
                _states.RequestStateChange(originalState);
                _clientConfig.SetCVar(CCVars.LobbyMusicEnabled, originalEnabled);
                _clientConfig.SetCVar(CCVars.LobbyMusicVolume, originalVolume);
            }
        });
    }

    public sealed class DeferredRulesScreen : State
    {
        protected override void Startup()
        {
        }

        protected override void Shutdown()
        {
        }
    }
    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (var child in parent.Children)
        {
            yield return child;
            foreach (var nested in Descendants(child))
                yield return nested;
        }
    }

    private static void AssertPictureInGlass(Control pane, AnimatedTextureRect video)
    {
        var television = pane.Parent!;
        Assert.That(television.RectClipContent && pane.RectClipContent, Is.True);
        Assert.That(pane.Position.X, Is.GreaterThan(0f));
        Assert.That(pane.Position.Y, Is.GreaterThan(0f));
        Assert.That(pane.Position.X + pane.Size.X, Is.LessThan(television.Size.X));
        Assert.That(pane.Position.Y + pane.Size.Y, Is.LessThan(television.Size.Y));
        Assert.That(pane.Size.X / pane.Size.Y, Is.EqualTo(11f / 10f).Within(0.02f));
        Assert.That(video.Position, Is.EqualTo(Vector2.Zero));
        Assert.That(video.Size, Is.EqualTo(pane.Size));
        Assert.That(video.DisplayRect.Size, Is.EqualTo(pane.Size));
        Assert.That(video.DisplayRect.Stretch, Is.EqualTo(TextureRect.StretchMode.KeepAspectCovered));
    }
    private static Button FindButton(Control popup, string loc)
        => Descendants(popup).OfType<Button>().Single(button => button.Text == Loc.GetString(loc));

    private static void AssertPage(Control popup, int page, AnimatedTextureRect sharedVideo)
    {
        var counter = Loc.GetString("blackm-rules-page-count", ("page", page), ("total", 3));
        Assert.That(Descendants(popup).OfType<Label>().Any(label => label.Text == counter), Is.True);
        var footage = Descendants(popup).OfType<AnimatedTextureRect>().Single();
        Assert.That(footage, Is.SameAs(sharedVideo), "Changing pages must not restart the video control.");
        Assert.That(footage.DisplayRect.Texture, Is.Not.Null);
    }

    private static void Advance(BlackMRulesPopup popup, float delta)
    {
        typeof(BlackMRulesPopup).GetMethod("FrameUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(popup, new object[] { new FrameEventArgs(delta) });
    }

    private static void Click(Control popup, Button button)
    {
        popup.Measure(new Vector2(980, 700));
        popup.Arrange(UIBox2.FromDimensions(0, 0, 980, 700));

        var relative = button.Size / 2f;
        var relativePixels = relative * button.UIScale;
        var global = new Vector2(button.GlobalPixelPosition.X, button.GlobalPixelPosition.Y);
        var pointer = new ScreenCoordinates(global + relativePixels, WindowId.Invalid);
        button.MuteSounds = true;

        var down = new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Down, pointer, true, relative, relativePixels);
        var up = new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Up, pointer, true, relative, relativePixels);
        typeof(BaseButton).GetMethod("KeyBindDown", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(button, new object[] { down });
        typeof(BaseButton).GetMethod("KeyBindUp", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(button, new object[] { up });
    }
}
