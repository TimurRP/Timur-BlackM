using System.Numerics;
using System.Reflection;
using Content.Client._BlackM.Ghost.Customization;
using Content.Client._BlackM.SecurityCommand;
using Content.IntegrationTests.Fixtures;
using Content.Shared._BlackM.Ghost.Customization;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.UserInterface;

public sealed class BlackMClientWindowTest : GameTest
{
    [Test]
    public async Task GhostThemePreviewAdvancesFrames()
    {
        await Client.WaitAssertion(() =>
        {
            using var window = new GhostCustomizationWindow();
            window.OpenCentered();
            try
            {
                const string id = "GhostHeadCrab";
                window.UpdateState(new GhostCustomizationBoundUserInterfaceState(
                    [new GhostCustomizationOptionState(id, id, false, null)], id));

                var preview = window.FindControl<AnimatedTextureRect>("PreviewSprite");
                var frame = preview.DisplayRect.Texture;
                Assert.That(preview.VisibleInTree, Is.True);
                Assert.That(frame, Is.Not.Null);
                UpdateFrame(window, 0.15f);
                Assert.That(preview.DisplayRect.Texture, Is.Not.SameAs(frame));

                window.UpdateState(new GhostCustomizationBoundUserInterfaceState([], string.Empty));
                Assert.That(preview.Visible, Is.False);
                Assert.That(preview.DisplayRect.Texture, Is.Null);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Test]
    public async Task SecurityCommandKeepsControlsInsideViewportAfterResize()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        await Client.WaitAssertion(() =>
        {
            var root = ui.WindowRoot;
            var original = root.Size;
            using var window = new SecurityCommandWindow(CEntMan.System<SecurityCommandClientSystem>());
            try
            {
                ResizeRoot(root, new Vector2(1366, 768));
                window.OpenCenteredLeft();
                foreach (var size in new Vector2[] { new(1366, 768), new(853, 480), new(1280, 720) })
                {
                    ResizeRoot(root, size);
                    UpdateFrame(window, 1f / 60f);
                    ResizeRoot(root, size);
                    AssertFits(window, root.GlobalRect);
                    foreach (var name in new[] { "MapPanel", "OrderBar", "OrderText", "CenterMeButton", "ToolRow" })
                        AssertFits(window.FindControl<Control>(name), window.GlobalRect);
                    var mapPanel = window.FindControl<Control>("MapPanel");
                    AssertFits(mapPanel.Children[0], mapPanel.GlobalRect);
                    var tools = window.FindControl<Control>("ToolRow");
                    Assert.That(tools.ChildCount, Is.EqualTo(6));
                    foreach (var tool in tools.Children)
                        AssertFits(tool, window.GlobalRect);
                }
            }
            finally
            {
                window.Close();
                ResizeRoot(root, original);
            }
        });
    }

    private static void ResizeRoot(Control root, Vector2 size)
    {
        root.Measure(size);
        root.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
    }

    private static void UpdateFrame(Control control, float seconds)
    {
        typeof(Control).GetMethod("DoFrameUpdateRecursive", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(control, [new FrameEventArgs(seconds)]);
    }

    private static void AssertFits(Control child, UIBox2 bounds)
    {
        const float tolerance = 1f;
        var rect = child.GlobalRect;
        Assert.That(child.VisibleInTree, Is.True, $"{child.Name} is hidden");
        Assert.That(child.Size.X, Is.GreaterThan(0f), $"{child.Name} has no width");
        Assert.That(child.Size.Y, Is.GreaterThan(0f), $"{child.Name} has no height");
        Assert.That(rect.Left, Is.GreaterThanOrEqualTo(bounds.Left - tolerance), $"{child.Name} is clipped on the left");
        Assert.That(rect.Top, Is.GreaterThanOrEqualTo(bounds.Top - tolerance), $"{child.Name} is clipped on top");
        Assert.That(rect.Right, Is.LessThanOrEqualTo(bounds.Right + tolerance), $"{child.Name} is clipped on the right");
        Assert.That(rect.Bottom, Is.LessThanOrEqualTo(bounds.Bottom + tolerance), $"{child.Name} is clipped at the bottom");
    }
}
