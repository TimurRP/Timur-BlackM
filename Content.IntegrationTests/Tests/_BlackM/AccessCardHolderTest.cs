#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._BlackM.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Robust.Shared.Containers;

namespace Content.IntegrationTests.Tests._BlackM;

public sealed class AccessCardHolderTest : GameTest
{
    [SidedDependency(Side.Server)] private readonly AccessCardHolderSystem _cardHolder = null!;
    [SidedDependency(Side.Server)] private readonly AccessReaderSystem _accessReader = null!;
    [SidedDependency(Side.Server)] private readonly SharedContainerSystem _container = null!;

    [Test]
    [RunOnSide(Side.Server)]
    public async Task CardAccessFollowsInsertedBadges()
    {
        var card = SSpawn("AccessCardHolder");
        var badge = SSpawn("BadgeSecurity");
        var reader = SSpawn(null);
        var readerComponent = SEntMan.AddComponent<AccessReaderComponent>(reader);
        _accessReader.TryAddAccess((reader, readerComponent), "Security");

        var container = _cardHolder.GetBadgeContainer(card);
        Assert.That(container, Is.Not.Null);
        Assert.That(_accessReader.IsAllowed(_accessReader.FindAccessTags(card, [card]), [], reader, readerComponent), Is.False);

        Assert.That(_container.Insert(badge, container!), Is.True);
        Assert.That(_accessReader.IsAllowed(_accessReader.FindAccessTags(card, [card]), [], reader, readerComponent), Is.True);

        Assert.That(_container.Remove(badge, container!), Is.True);
        Assert.That(_accessReader.IsAllowed(_accessReader.FindAccessTags(card, [card]), [], reader, readerComponent), Is.False);
    }
}
