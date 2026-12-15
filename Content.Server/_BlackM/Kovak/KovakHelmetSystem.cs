// SPDX-FileCopyrightText: 2026 BlackM Project
// SPDX-License-Identifier: CC-BY-SA-3.0

using Content.Server.Chat.Systems;
using Content.Shared._BlackM.Kovak;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.DoAfter;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Server._BlackM.Kovak;

public sealed partial class KovakHelmetSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ClothingSystem _clothing = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<KovakHelmetToggleMessage>(OnToggleAttempt);
        SubscribeLocalEvent<KovakHelmetComponent, GetItemActionsEvent>(OnGetActions);
        SubscribeLocalEvent<KovakHelmetComponent, ToggleKovakVisorEvent>(OnToggleVisor);
        SubscribeLocalEvent<KovakHelmetComponent, KovakHelmetToggleDoAfterEvent>(OnToggleComplete);
    }

    private void OnGetActions(Entity<KovakHelmetComponent> ent, ref GetItemActionsEvent args)
    {
        if (args.SlotFlags != SlotFlags.HEAD)
            return;

        args.AddAction(ref ent.Comp.ToggleActionEntity, "ActionBMKovakVisor");
        _actions.SetToggled(ent.Comp.ToggleActionEntity, ent.Comp.IsOpen);
        Dirty(ent);
    }

    private void OnToggleVisor(Entity<KovakHelmetComponent> ent, ref ToggleKovakVisorEvent args)
    {
        if (!args.Handled && args.Action.Owner == ent.Comp.ToggleActionEntity)
            args.Handled = StartToggle(args.Performer, ent.Owner, ent.Comp, true);
    }

    private void OnToggleAttempt(KovakHelmetToggleMessage msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } player)
            return;

        var helmet = GetEntity(msg.Helmet);
        if (TryComp<KovakHelmetComponent>(helmet, out var comp))
            StartToggle(player, helmet, comp, IsWornBy(player, helmet));
    }

    private bool IsWornBy(EntityUid player, EntityUid helmet)
    {
        return _inventory.TryGetSlotEntity(player, "head", out var equipped) && equipped == helmet;
    }

    private bool CanToggle(EntityUid player, EntityUid helmet, bool worn)
    {
        if (!_blocker.CanInteract(player, helmet))
            return false;

        return worn
            ? IsWornBy(player, helmet)
            : _interaction.CanAccess(player, helmet) && _interaction.InRangeUnobstructed(player, helmet);
    }

    private bool StartToggle(EntityUid player, EntityUid helmet, KovakHelmetComponent comp, bool worn)
    {
        if (!CanToggle(player, helmet, worn))
            return false;

        return _doAfter.TryStartDoAfter(new DoAfterArgs(
            EntityManager,
            player,
            comp.ToggleDelay,
            new KovakHelmetToggleDoAfterEvent(),
            helmet,
            target: worn ? player : helmet)
        {
            NeedHand = false,
            BreakOnMove = true,
            BreakOnDamage = true,
            CancelDuplicate = false,
        });
    }

    private void OnToggleComplete(EntityUid uid, KovakHelmetComponent comp, KovakHelmetToggleDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !CanToggle(args.User, uid, args.Target == args.User))
            return;

        args.Handled = true;
        comp.IsOpen = !comp.IsOpen;
        _actions.SetToggled(comp.ToggleActionEntity, comp.IsOpen);
        Dirty(uid, comp);

        _clothing.SetEquippedPrefix(uid, comp.IsOpen
            ? comp.OpenEquippedPrefix
            : comp.ClosedEquippedPrefix);

        var sound = comp.IsOpen ? comp.OpenSound : comp.CloseSound;
        if (sound != null)
            _audio.PlayPvs(sound, uid);

        var message = comp.IsOpen ? comp.OpenMessage : comp.CloseMessage;
        _chat.SendKovakStatus(args.User, comp.SpeakerName, message, comp.MessageColor);
    }
}
