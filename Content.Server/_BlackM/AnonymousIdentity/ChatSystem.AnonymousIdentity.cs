using Content.Shared._BlackM.AnonymousIdentity;
using Content.Shared.IdentityManagement;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    [Dependency] private AnonymousIdentitySystem _anonymousIdentity = default!;

    private string? AnonymousSpeakerName(EntityUid source, string publicName, string? nameOverride)
    {
        if (nameOverride != null || !HasComp<AnonymousIdentityComponent>(source) ||
            publicName != Identity.Name(source, EntityManager))
            return null;

        return Name(source);
    }

    private string RecipientMessage(EntityUid? viewer, string publicMessage, string? observerMessage) =>
        observerMessage != null && viewer is {} uid && _anonymousIdentity.IsAdminObserver(uid)
            ? observerMessage
            : publicMessage;
}
