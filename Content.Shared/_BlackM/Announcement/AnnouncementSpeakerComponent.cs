using Robust.Shared.Audio;
using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.Announcement;

[RegisterComponent]
public sealed partial class AnnouncementSpeakerComponent : Component
{
    [DataField]
    public float Range = 16f;

    [DataField]
    public float Volume = 3f;
}

[Serializable, NetSerializable]
public sealed class AnnouncementSpeakerSoundEvent : EntityEventArgs
{
    public readonly ResolvedSoundSpecifier Sound;
    public readonly AudioParams Params;
    public readonly List<NetEntity> Maps;

    public AnnouncementSpeakerSoundEvent(ResolvedSoundSpecifier sound, AudioParams audioParams, List<NetEntity> maps)
    {
        Sound = sound;
        Params = audioParams;
        Maps = maps;
    }
}
