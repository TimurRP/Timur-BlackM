#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Robust.Client.ResourceManagement;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._BlackM;

public sealed class PassportAudioTest : GameTest
{
    private static readonly ProtoId<SoundCollectionPrototype> PageFlip = "PassportPageFlip";

    [SidedDependency(Side.Client)] private SharedAudioSystem _audio = null!;
    [SidedDependency(Side.Client)] private IResourceCache _resources = null!;

    [Test]
    [RunOnSide(Side.Client)]
    public async Task PageFlipResolvesToLoadableAudio()
    {
        var collection = CProtoMan.Index(PageFlip);
        Assert.That(collection.PickFiles, Has.Count.EqualTo(3));

        var resolved = _audio.ResolveSound(new SoundCollectionSpecifier(PageFlip));
        Assert.That(collection.PickFiles.ConvertAll(path => path.ToString()), Does.Contain(_audio.GetAudioPath(resolved)));

        foreach (var path in collection.PickFiles)
            Assert.That(_resources.TryGetResource<AudioResource>(path, out _), Is.True, path.ToString());
    }
}
