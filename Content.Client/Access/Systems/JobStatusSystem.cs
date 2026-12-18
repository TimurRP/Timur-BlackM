// BlackM // Start
using Content.Client._BlackM.StatusIcons;
// BlackM // End
using Content.Client.Overlays;
using Content.Shared.Access.Systems;
using Content.Shared.StatusIcon;
using Content.Shared.StatusIcon.Components;
using Robust.Shared.Prototypes;

namespace Content.Client.Access.Systems;

public sealed partial class JobStatusSystem : SharedJobStatusSystem
{
    // BlackM // Start
    [Dependency] private AdminGhostStatusSystem _adminGhostIcons = default!;
    // BlackM // End
    [Dependency] private ShowCrewIconsSystem _showCrewIcons = default!;

    private static readonly ProtoId<StatusIconPrototype> CrewBorderIcon = "CrewBorderIcon";
    private static readonly ProtoId<StatusIconPrototype> CrewUncertainBorderIcon = "CrewUncertainBorderIcon";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<JobStatusComponent, GetStatusIconsEvent>(OnGetStatusIconsEvent);
    }

    // show the status icons if the player has the correponding HUDs
    private void OnGetStatusIconsEvent(Entity<JobStatusComponent> ent, ref GetStatusIconsEvent ev)
    {
        // BlackM // Start
        if (_adminGhostIcons.CanSeeRestrictedIcons && ent.Comp.JobStatusIcon is { } jobIcon)
            ev.StatusIcons.Add(ProtoMan.Index(jobIcon));
        // BlackM // End

        if (_showCrewIcons.IsActive)
        {
            if (_showCrewIcons.UncertainCrewBorder)
                ev.StatusIcons.Add(ProtoMan.Index(CrewUncertainBorderIcon));
            else if (ent.Comp.IsCrew)
                ev.StatusIcons.Add(ProtoMan.Index(CrewBorderIcon));
        }
    }
}
