using Content.Shared.Chat;
using Content.Shared.IdentityManagement;
using Content.Shared.IdentityManagement.Components;

namespace Content.Shared._BlackM.AnonymousIdentity;

public sealed partial class AnonymousIdentitySystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<AnonymousIdentityComponent, SeeIdentityAttemptEvent>(OnSeeIdentityAttempt);
        SubscribeLocalEvent<AnonymousIdentityComponent, TransformSpeakerNameEvent>(OnTransformSpeaker);
    }

    private void OnSeeIdentityAttempt(EntityUid uid, AnonymousIdentityComponent comp, SeeIdentityAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnTransformSpeaker(EntityUid uid, AnonymousIdentityComponent comp, TransformSpeakerNameEvent args)
    {
        if (args.VoiceName == Name(uid))
            args.VoiceName = Identity.Name(uid, EntityManager);
    }
}
