using Content.Client.Overlays;
using Content.Shared.Mindshield;
using Content.Shared.Mindshield.Components;
using Content.Shared.StatusIcon;
using Content.Shared.StatusIcon.Components;

namespace Content.Client._BlackM.StatusIcons;

public sealed partial class BlackMMindShieldIconSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MindShieldStatusComponent, GetStatusIconsEvent>(OnGetStatusIcons,
            after: [typeof(ShowMindShieldIconsSystem)]);
    }

    private void OnGetStatusIcons(Entity<MindShieldStatusComponent> ent, ref GetStatusIconsEvent args)
    {
        args.StatusIcons.RemoveAll(static icon =>
            icon is StatusIconPrototype status && status.ID == MindShieldSystem.StatusIcon.Id);
    }
}
