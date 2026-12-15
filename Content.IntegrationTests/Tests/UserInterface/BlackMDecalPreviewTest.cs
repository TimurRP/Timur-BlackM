using System.Numerics;
using Content.Client.Decals.UI;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Decals;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.Utility;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.UserInterface;

public sealed class BlackMDecalPreviewTest : GameTest
{
    [Test]
    public async Task BlackMesaLogoUsesSmallIconWithoutChangingWorldSprite()
    {
        var prototypes = Client.ResolveDependency<IPrototypeManager>();

        await Client.WaitAssertion(() =>
        {
            const string id = "BlackMBlackMesa10x4White";
            var decal = prototypes.Index<DecalPrototype>(id);
            var sprites = CEntMan.System<SpriteSystem>();
            using var window = new DecalPlacerWindow();
            window.Populate([decal]);

            var button = window.FindControl<Control>("Grid").Children[0] as TextureButton;
            Assert.That(button, Is.Not.Null);
            button!.Measure(new Vector2(250, 500));
            Assert.That(button.Name, Is.EqualTo(id));
            Assert.That(button.TextureNormal!.Size, Is.EqualTo(new Vector2i(32, 32)));
            Assert.That(button.DesiredSize, Is.EqualTo(new Vector2(32, 32)));
            Assert.That(sprites.Frame0(decal.Sprite).Size, Is.EqualTo(new Vector2i(320, 128)));
        });
    }
}
