using Content.Shared._BlackM.Zombies;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.Zombies;

public sealed partial class XenInfectedInitializationSystem
{
    [Dependency] private SharedAudioSystem _emergenceAudio = default!;
    [Dependency] private IGameTiming _clock = default!;

    private static readonly SoundPathSpecifier RockSlide = new("/Audio/_BlackM/Mobs/xen_infected/emerge.ogg");

    private void StartEmergence(EntityUid uid)
    {
        var emerging = EnsureComp<XenEmergingComponent>(uid);
        emerging.EndTime = _clock.CurTime + XenEmergingComponent.Duration;
        Dirty(uid, emerging);
        _emergenceAudio.PlayPvs(RockSlide, uid);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<XenEmergingComponent>();
        while (query.MoveNext(out var uid, out var emerging))
        {
            if (_clock.CurTime >= emerging.EndTime)
                RemCompDeferred<XenEmergingComponent>(uid);
        }
    }
}
