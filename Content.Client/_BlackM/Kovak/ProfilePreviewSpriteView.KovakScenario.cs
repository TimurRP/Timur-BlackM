using Content.Client._BlackM.Kovak;
using Content.Shared._BlackM.Kovak;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Client.Lobby.UI.ProfileEditorControls;

public sealed partial class ProfilePreviewSpriteView
{
    public bool IsKovakPreviewJobUnavailable(ProtoId<JobPrototype> job)
    {
        return KovakLobbyView.IsCanonical(EntMan) && KovakScenarioRoles.IsHiddenJob(job);
    }

    private ProtoId<StartingGearPrototype>? ResolveKovakPreviewGear(JobPrototype job)
    {
        return KovakScenarioRoles.ResolveStartingGear(new ProtoId<JobPrototype>(job.ID),
            job.StartingGear, KovakLobbyView.IsCanonical(EntMan));
    }
}
