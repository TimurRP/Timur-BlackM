using Content.Shared.DragDrop;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Storage.Components;
using Content.Shared.Verbs;
using Robust.Shared.Physics.Events;
using Robust.Shared.Utility;

namespace Content.Shared._BlackM.Vehicles.Helicopter;

public abstract partial class SharedBMHelicopterSystem
{
    private static readonly SpriteSpecifier DropIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/drop.svg.192dpi.png"));

    private void InitializeDrops()
    {
        SubscribeLocalEvent<BMHelicopterHatchComponent, InteractUsingEvent>(OnHatchInteractUsing);
        SubscribeLocalEvent<BMHelicopterHatchComponent, CanDropTargetEvent>(OnHatchCanDrop);
        SubscribeLocalEvent<BMHelicopterHatchComponent, DragDropTargetEvent>(OnHatchDragDrop);
        SubscribeLocalEvent<BMHelicopterHatchComponent, GetVerbsEvent<Verb>>(OnHatchDropVerb);
        SubscribeLocalEvent<BMHelicopterBulletComponent, PreventCollideEvent>(OnBulletPreventCollide);
    }

    public bool CanDropOut(EntityUid uid)
    {
        if (HasComp<MobStateComponent>(uid) || HasComp<BMHelicopterHatchComponent>(uid))
            return false;

        if (Transform(uid).Anchored)
            return false;

        return HasComp<ItemComponent>(uid) || HasComp<EntityStorageComponent>(uid);
    }

    private void OnHatchInteractUsing(Entity<BMHelicopterHatchComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryGetInterior(ent, out var interior))
            return;

        if (!IsAirborne(interior.Comp.State))
        {
            args.Handled = true;
            if (Net.IsServer)
                Disembark(ent, args.User);
            return;
        }

        if (!CanDropOut(args.Used))
            return;

        args.Handled = true;
        if (Net.IsServer)
            DropOut(ent, args.Used, args.User);
    }

    private void OnHatchCanDrop(Entity<BMHelicopterHatchComponent> ent, ref CanDropTargetEvent args)
    {
        if (!CanDropOut(args.Dragged))
            return;

        args.Handled = true;
        args.CanDrop = true;
    }

    private void OnHatchDragDrop(Entity<BMHelicopterHatchComponent> ent, ref DragDropTargetEvent args)
    {
        if (args.Handled || !CanDropOut(args.Dragged))
            return;

        args.Handled = true;
        if (Net.IsServer)
            DropOut(ent, args.Dragged, args.User);
    }

    private void OnHatchDropVerb(Entity<BMHelicopterHatchComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;

        if (args.Using is { } used && CanDropOut(used))
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("bm-heli-verb-drop"),
                Icon = DropIcon,
                Priority = 2,
                Act = () =>
                {
                    if (Net.IsServer)
                        DropOut(ent, used, user);
                },
            });
        }

        if (TryComp<PullerComponent>(user, out var puller) && puller.Pulling is { } pulled && CanDropOut(pulled))
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("bm-heli-verb-drop-pulled", ("item", Name(pulled))),
                Icon = DropIcon,
                Priority = 2,
                Act = () =>
                {
                    if (Net.IsServer)
                        DropOut(ent, pulled, user);
                },
            });
        }
    }

    private void OnBulletPreventCollide(Entity<BMHelicopterBulletComponent> ent, ref PreventCollideEvent args)
    {
        if (Timing.CurTime < ent.Comp.ArmAt)
            args.Cancelled = true;
    }

    protected virtual void DropOut(Entity<BMHelicopterHatchComponent> hatch, EntityUid item, EntityUid user)
    {
    }
}
