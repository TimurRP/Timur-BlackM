using Content.Shared.Access.Systems;
using Content.Shared.Popups;
using Content.Shared.UserInterface;

namespace Content.Server._BlackM.Access;

[RegisterComponent]
public sealed partial class CardControlledInterfaceComponent : Component;

public sealed partial class CardControlledInterfaceSystem : EntitySystem
{
    [Dependency] private readonly AccessReaderSystem _reader = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CardControlledInterfaceComponent, BoundUserInterfaceMessageAttempt>(OnMessageAttempt);
    }

    private void OnMessageAttempt(Entity<CardControlledInterfaceComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.Cancelled || !TryComp<ActivatableUIComponent>(ent.Owner, out var ui) ||
            !Equals(args.UiKey, ui.Key) || _reader.IsAllowed(args.Actor, ent.Owner))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("research-console-no-access-popup"), ent.Owner, args.Actor);
    }
}
