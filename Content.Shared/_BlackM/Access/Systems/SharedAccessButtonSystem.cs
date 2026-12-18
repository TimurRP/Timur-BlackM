using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.DeviceLinking.Components;
using Content.Shared.DeviceLinking.Systems;
using Content.Shared.Interaction;
using Robust.Shared.Timing;

namespace Content.Shared._BlackM.Access.Systems;

public abstract partial class SharedAccessButtonSystem : EntitySystem
{
    [Dependency] protected IGameTiming Timing = default!;
    [Dependency] protected SharedAccessCardHolderSystem CardHolder = default!;
    [Dependency] protected DeviceLinkSystem DeviceLink = default!;
    [Dependency] private AccessReaderSystem _accessReader = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AccessButtonComponent, InteractUsingEvent>(OnInteractUsing);
    }

    private void OnInteractUsing(EntityUid uid, AccessButtonComponent component, InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (!HasComp<AccessCardHolderComponent>(args.Used))
            return;

        args.Handled = true;

        if (Timing.CurTime < component.NextPressAllowed)
            return;

        component.NextPressAllowed = Timing.CurTime + TimeSpan.FromSeconds(component.PressCooldown);

        TryPress(uid, args.Used, args.User, component);
    }

    protected virtual bool TryPress(EntityUid uid, EntityUid card, EntityUid user, AccessButtonComponent component)
    {
        return IsAllowed(uid, card, component);
    }

    protected bool IsAllowed(EntityUid uid, EntityUid card, AccessButtonComponent component)
    {
        var tags = CardHolder.GetAccessTags(card);

        if (!TryComp<DeviceLinkSourceComponent>(uid, out var source))
            return true;

        foreach (var target in DeviceLink.GetLinkedSinks((uid, source), component.Port))
        {
            if (TryComp<AccessReaderComponent>(target, out var reader)
                && !_accessReader.IsAllowed(tags, [], target, reader))
                return false;
        }

        return true;
    }
}
