using System;
using System.IO;
using Content.Server._BlackM.DiscordAuth;
using NUnit.Framework;

namespace Content.Tests.Server.DiscordAuth;

[TestFixture]
public sealed class DiscordAuthStorageTest
{
    [Test]
    public void VerifiedLinkPersistsAcrossReload()
    {
        var directory = Directory.CreateTempSubdirectory("blackm-discord-auth-");
        try
        {
            var storage = new DiscordAuthStorage(directory.FullName);
            Assert.That(storage.IsVerified("first-user"), Is.False);
            Assert.That(storage.TryLink("first-user", "Example", "123456", out _), Is.True);

            var reopened = new DiscordAuthStorage(directory.FullName);
            Assert.That(reopened.IsVerified("first-user"), Is.True);
            Assert.That(reopened.TryGetUserIdByDiscordId("123456", out var userId), Is.True);
            Assert.That(userId, Is.EqualTo("first-user"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public void DiscordIdCannotBeAssignedToTwoGameUsers()
    {
        var storage = new DiscordAuthStorage(null);
        Assert.That(storage.TryLink("first-user", "First", "123456", out _), Is.True);
        Assert.That(storage.TryLink("second-user", "Second", "123456", out var conflict), Is.False);
        Assert.That(conflict, Is.EqualTo("first-user"));
        Assert.That(storage.IsVerified("second-user"), Is.False);
    }
}
