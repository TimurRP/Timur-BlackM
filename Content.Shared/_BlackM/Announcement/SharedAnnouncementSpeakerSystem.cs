using Content.Shared._BlackM.CCVar;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Shared._BlackM.Announcement;

public abstract partial class SharedAnnouncementSpeakerSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _sharedAudio = default!;

    public void PlayAnnouncement(SoundSpecifier? sound, Filter filter, AudioParams? audioParams = null)
    {
        if (sound != null)
            PlayAnnouncement(_sharedAudio.ResolveSound(sound), filter, audioParams ?? sound.Params);
    }

    public void PlayAnnouncement(ResolvedSoundSpecifier sound, Filter filter, AudioParams? audioParams = null)
    {
        if (_net.IsClient)
            return;

        if (!_cfg.GetCVar(BlackMCVars.AnnouncementSpeakers))
        {
            _sharedAudio.PlayGlobal(sound, filter, true, audioParams);
            return;
        }

        RaiseNetworkEvent(new AnnouncementSpeakerSoundEvent(sound, audioParams ?? AudioParams.Default, GetSpeakerMaps()), filter);
    }

    private List<NetEntity> GetSpeakerMaps()
    {
        var maps = new List<NetEntity>();
        var query = EntityQueryEnumerator<AnnouncementSpeakerComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapUid is not { } map)
                continue;

            var netMap = GetNetEntity(map);
            if (!maps.Contains(netMap))
                maps.Add(netMap);
        }

        return maps;
    }
}
