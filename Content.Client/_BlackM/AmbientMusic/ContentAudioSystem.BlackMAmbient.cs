using Robust.Shared.Audio.Components;

namespace Content.Client.Audio;

public sealed partial class ContentAudioSystem
{
    internal bool NativeAmbientScoreBusy => TryComp<AudioComponent>(_ambientMusicStream, out _) || _fadingOut.Count != 0;
}
