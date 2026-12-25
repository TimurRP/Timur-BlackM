using System;
using System.Collections.Generic;
using System.Linq;
using Content.Server.EUI;
using Content.Server.Ghost;
using Content.Server.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Ghost.Systems;
using Content.Shared._BlackM.Headcrab;
using Content.Shared._BlackM.Medical;
using Content.Shared._BlackM.SecurityCommand;
using Content.Shared.Body;
using Content.Shared.GameTicking;
using Content.Shared.Hands.Components;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.Overlays;
using Content.Shared.Zombies;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._BlackM.Headcrab;

public sealed partial class HeadcrabSystem
{
    [Dependency] private IPlayerManager _rescuePlayers = default!;
    [Dependency] private EuiManager _rescueEuis = default!;
    [Dependency] private ServerGameTicker _rescueTicker = default!;
    [Dependency] private GhostSystem _rescueGhosts = default!;
    [Dependency] private BodySystem _rescueBodySystem = default!;

    [Dependency] private SharedJobSystem _rescueJobs = default!;

    private static readonly EntProtoId RescueObserver = "HeadcrabRescueObserver";
    private static readonly EntProtoId CrabRemains = "SpentHeadcrab";
    private static readonly Color CaptureLighting = Color.FromHex("#808080");

    private readonly Dictionary<EntityUid, CaptureRecord> _captures = new();
    private readonly Dictionary<NetUserId, RescueNotice> _rescueNotices = new();
    private long _captureSerial;

    private sealed class CaptureRecord(EntityUid body, EntityUid crab, EntityUid crabMind, long serial)
    {
        public readonly EntityUid Body = body;
        public readonly EntityUid Crab = crab;
        public readonly EntityUid CrabMind = crabMind;
        public readonly long Serial = serial;
        public EntityUid? Helmet;
        public EntityUid? OwnerMind;
        public EntityUid? Waiter;
        public NetUserId? OwnerUser;
        public bool OwnerPending;
        public bool OriginalPreventGhosting;
        public bool OriginalPreventSuicide;
        public bool FlagsSet;
        public bool Busy = true;
        public bool Released;
        public bool Applied;
        public NightVisionComponent? OriginalVision;
        public NightVisionComponent? AppliedVision;
        public Color OriginalLighting;
        public HashSet<ProtoId<NpcFactionPrototype>> OriginalFactions = new();
        public readonly HashSet<string> RemovedHands = new();
        public readonly Dictionary<EntityUid, (string Slot, bool Hand)> StashedItems = new();
        public ProtoId<JobPrototype>? OriginalJob;
        public EntProtoId? CommanderAction;
        public EntProtoId? ReceiverAction;
    }

    private sealed class RescueNotice(long serial, HeadcrabRescuePhase phase)
    {
        public readonly long Serial = serial;
        public HeadcrabRescuePhase Phase = phase;
        public HeadcrabRescueEui? Ui;
    }

    private void InitializeRescue()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => ClearRescues());
        SubscribeLocalEvent<HeadcrabRescueObserverComponent, BeforeMindRemovedMessage>(OnWaiterMindRemoved);
        SubscribeLocalEvent<HeadcrabRescueObserverComponent, GhostAttemptEvent>(OnWaiterGhostAttempt);
    }

    private void OnWaiterMindRemoved(EntityUid uid, HeadcrabRescueObserverComponent comp, BeforeMindRemovedMessage args)
    {
        var record = _captures.Values.FirstOrDefault(c => c.Waiter == uid && c.OwnerMind == args.Mind.Owner);
        if (record != null)
            RestoreWaitingFlags(record);
    }

    private void OnWaiterGhostAttempt(EntityUid uid, HeadcrabRescueObserverComponent comp, ref GhostAttemptEvent args)
    {
        var mind = args.Mind;
        if (_captures.Values.Any(c => c.OwnerPending && c.Waiter == uid && c.OwnerMind == mind))
            args.Cancelled = true;
    }

    private bool BeginCapture(EntityUid body, EntityUid crab, EntityUid crabMind, out CaptureRecord record)
    {
        record = new CaptureRecord(body, crab, crabMind, ++_captureSerial);
        if (_captures.ContainsKey(body) || HasComp<ZombieComponent>(body))
            return false;

        if (_mind.TryGetMind(body, out var ownerId, out var owner))
        {
            if (ownerId == crabMind || owner.OwnedEntity != body)
                return false;

            record.OwnerMind = ownerId;
            record.OwnerUser = owner.UserId;
            record.OriginalPreventGhosting = owner.PreventGhosting;
            record.OriginalPreventSuicide = owner.PreventSuicide;
            _rescueJobs.MindTryGetJobId(ownerId, out record.OriginalJob);
        }
        else if (HasComp<ActorComponent>(body) || HasComp<VisitingMindComponent>(body))
        {
            return false;
        }

        if (TryComp<NightVisionComponent>(body, out var vision))
        {
            record.OriginalVision = vision;
            record.OriginalLighting = vision.LightingColor;
        }

        if (TryComp<NpcFactionMemberComponent>(body, out var faction))
            record.OriginalFactions.UnionWith(faction.Factions);

        if (TryComp<SecurityCommanderComponent>(body, out var commander))
            record.CommanderAction = commander.Action;
        if (TryComp<SecurityOrderReceiverComponent>(body, out var receiver))
            record.ReceiverAction = receiver.MapAction;

        _captures.Add(body, record);
        return true;
    }

    private bool ParkOwner(CaptureRecord record)
    {
        if (record.OwnerMind is not { } ownerId)
            return !_mind.TryGetMind(record.Body, out _, out _) && !HasComp<ActorComponent>(record.Body);

        if (!TryComp<MindComponent>(ownerId, out var mind) ||
            mind.OwnedEntity != record.Body ||
            mind.UserId != record.OwnerUser)
            return false;

        var coordinates = _transform.GetMoverCoordinates(record.Body);
        if (!coordinates.IsValid(EntityManager))
            return false;

        var waiter = SpawnAtPosition(RescueObserver, coordinates);
        record.Waiter = waiter;
        record.OwnerPending = true;
        _mind.TransferTo(ownerId, waiter, ghostCheckOverride: true, mind: mind);
        if (mind.OwnedEntity != waiter || mind.VisitingEntity != null)
            return false;

        mind.PreventGhosting = true;
        mind.PreventSuicide = true;
        record.FlagsSet = true;
        return !_mind.TryGetMind(record.Body, out _, out _) && !HasComp<ActorComponent>(record.Body);
    }

    private void CommitCapture(CaptureRecord record)
    {
        record.Busy = false;
        if (record.OwnerPending)
            PublishNotice(record, CurrentPhase(record));
    }

    private bool StillOwnsWaiter(CaptureRecord record, out MindComponent mind)
    {
        mind = default!;
        if (record.OwnerMind is not { } ownerId || record.Waiter is not { } waiter ||
            TerminatingOrDeleted(waiter) || EntityManager.IsQueuedForDeletion(waiter) ||
            !TryComp<MindComponent>(ownerId, out var actual) ||
            actual.UserId != record.OwnerUser || actual.OwnedEntity != waiter ||
            actual.VisitingEntity != null ||
            !_mind.TryGetMind(waiter, out var installed, out _) || installed != ownerId)
            return false;

        if (record.OwnerUser is { } user &&
            (!_mind.TryGetMind(user, out var registered, out _) || registered != ownerId))
            return false;

        mind = actual;
        return true;
    }

    private void RestoreWaitingFlags(CaptureRecord record)
    {
        if (!record.FlagsSet)
            return;

        record.FlagsSet = false;
        if (record.OwnerMind is not { } owner || !TryComp<MindComponent>(owner, out var mind))
            return;

        if (mind.PreventGhosting)
            mind.PreventGhosting = record.OriginalPreventGhosting;
        if (mind.PreventSuicide)
            mind.PreventSuicide = record.OriginalPreventSuicide;
    }

    private void DisposeWaiter(CaptureRecord record)
    {
        if (record.Waiter is not { } waiter || TerminatingOrDeleted(waiter))
            return;

        if (!_mind.TryGetMind(waiter, out _, out _) && !HasComp<ActorComponent>(waiter))
            QueueDel(waiter);
    }

    private void AbortCapture(CaptureRecord record)
    {
        record.Busy = true;
        if (!TerminatingOrDeleted(record.Body))
        {
            if (_mind.TryGetMind(record.Body, out var occupant, out var crabMind) &&
                occupant == record.CrabMind && crabMind.OwnedEntity == record.Body &&
                BodyFree(record.Crab))
                _mind.TransferTo(occupant, record.Crab, ghostCheckOverride: true, mind: crabMind);

            if (HasComp<HeadcrabCapturedComponent>(record.Body))
                RemComp<HeadcrabCapturedComponent>(record.Body);
            if (record.Helmet is { } helmet && !TerminatingOrDeleted(helmet))
                Del(helmet);
            RestoreCaptureEffects(record, true);
        }

        if (record.OwnerPending)
        {
            if (StillOwnsWaiter(record, out var mind) && BodyFree(record.Body))
            {
                RestoreWaitingFlags(record);
                _mind.TransferTo(record.OwnerMind!.Value, record.Body, ghostCheckOverride: true, mind: mind);
                record.OwnerPending = false;
                RestoreSecurityEntitlement(record);
            }
            else if (record.OwnerMind is { } original && _mind.TryGetMind(record.Body, out var present, out _) && present == original)
                record.OwnerPending = false;
            else
                EndOwnerRescue(record, HeadcrabRescuePhase.Lost);
        }

        RestoreWaitingFlags(record);
        DisposeWaiter(record);
        _captures.Remove(record.Body);
    }

    private bool BodyFree(EntityUid body) =>
        !TerminatingOrDeleted(body) && !EntityManager.IsQueuedForDeletion(body) &&
        !_mind.TryGetMind(body, out _, out _) && !HasComp<ActorComponent>(body) &&
        !HasComp<VisitingMindComponent>(body);

    private bool IsCurrentBody(EntityUid body) =>
        !TerminatingOrDeleted(body) && !EntityManager.IsQueuedForDeletion(body) &&
        HasComp<HumanoidProfileComponent>(body) && HasComp<MobStateComponent>(body) &&
        !HasComp<ZombieComponent>(body);

    public bool CanReleaseCapturedBody(EntityUid body) => TryGetCapturedRescueEpisode(body, out _);

    public bool TryGetCapturedRescueEpisode(EntityUid body, out long episode)
    {
        episode = 0;
        if (!IsCurrentBody(body) || !HasComp<HeadcrabCapturedComponent>(body) ||
            !_captures.TryGetValue(body, out var record) || record.Busy || record.Released ||
            record.Helmet is not { } helmet || TerminatingOrDeleted(helmet) ||
            EntityManager.IsQueuedForDeletion(helmet) ||
            !_inventory.TryGetSlotEntity(body, "head", out var attached) || attached != helmet)
            return false;

        episode = record.Serial;
        return true;
    }

    public bool TryReleaseCapturedBody(EntityUid body) =>
        TryGetCapturedRescueEpisode(body, out var episode) && TryReleaseCapturedBody(body, episode);

    public bool TryReleaseCapturedBody(EntityUid body, long episode)
    {
        if (!TryGetCapturedRescueEpisode(body, out var current) || current != episode)
            return false;

        ReleaseCapture(_captures[body], true);
        return true;
    }

    private void ReleaseCapture(CaptureRecord record, bool canRestore)
    {
        if (record.Busy || record.Released)
            return;

        record.Busy = true;
        record.Released = true;
        try
        {
            var body = record.Body;
            _checkHeadSlots.Remove(body);
            if (TerminatingOrDeleted(body) || EntityManager.IsQueuedForDeletion(body))
            {
                EndOwnerRescue(record, HeadcrabRescuePhase.Lost);
                return;
            }

            if (HasComp<HeadcrabCapturedComponent>(body))
                RemComp<HeadcrabCapturedComponent>(body);
            if (record.Helmet is { } helmet && !TerminatingOrDeleted(helmet))
                Del(helmet);

            if (!canRestore)
            {
                ReleaseCapturedItems(body);
                EndOwnerRescue(record, HeadcrabRescuePhase.Lost);
                return;
            }

            if (_mind.TryGetMind(body, out var occupant, out var crabMind) &&
                occupant == record.CrabMind && crabMind.OwnedEntity == body)
            {
                ReleaseCrabMind(occupant, crabMind, body);
            }

            RestoreCaptureEffects(record, false);
            var coordinates = _transform.GetMoverCoordinates(body);
            if (coordinates.IsValid(EntityManager))
                SpawnAtPosition(CrabRemains, coordinates);

            if (record.OwnerPending && !BodyFree(body))
                EndOwnerRescue(record, HeadcrabRescuePhase.Lost);
            else if (record.OwnerPending && !_mobState.IsDead(body))
                ReturnOwner(record);
            else if (record.OwnerPending)
                PublishNotice(record, HeadcrabRescuePhase.PendingRevive);
        }
        finally
        {
            record.Busy = false;
            if (!record.OwnerPending)
                _captures.Remove(record.Body);
        }
    }

    private void ReleaseCrabMind(EntityUid mindId, MindComponent mind, EntityUid body)
    {
        if (mind.VisitingEntity is { } visited)
        {
            if (TryComp<GhostComponent>(visited, out _) &&
                TryComp<VisitingMindComponent>(visited, out var visit) && visit.MindId == mindId &&
                TryComp<ActorComponent>(visited, out var actor) &&
                _rescuePlayers.TryGetSessionById(mind.UserId, out var session) && actor.PlayerSession == session)
            {
                _mind.TransferTo(mindId, visited, ghostCheckOverride: true, mind: mind);
                return;
            }

            _mind.UnVisit(mindId, mind);
        }

        _rescueGhosts.SpawnGhost((mindId, mind), body);
    }

    private void ReturnOwner(CaptureRecord record)
    {
        if (!record.OwnerPending || !record.Released)
            return;

        if (!IsCurrentBody(record.Body) || !BodyFree(record.Body) ||
            !StillOwnsWaiter(record, out var mind))
        {
            EndOwnerRescue(record, HeadcrabRescuePhase.Lost);
            return;
        }

        if (_mobState.IsDead(record.Body))
            return;

        RestoreWaitingFlags(record);
        var ownerId = record.OwnerMind!.Value;
        _mind.TransferTo(ownerId, record.Body, ghostCheckOverride: true, mind: mind);
        if (mind.OwnedEntity != record.Body)
        {
            EndOwnerRescue(record, HeadcrabRescuePhase.Lost);
            return;
        }

        record.OwnerPending = false;
        RestoreSecurityEntitlement(record);
        PublishNotice(record, HeadcrabRescuePhase.Rescued);
        DisposeWaiter(record);
    }

    private void EndOwnerRescue(CaptureRecord record, HeadcrabRescuePhase phase)
    {
        if (!record.OwnerPending)
            return;

        var ownsWaiter = StillOwnsWaiter(record, out var mind);
        record.OwnerPending = false;
        RestoreWaitingFlags(record);
        if (_rescueTicker.RunLevel != GameRunLevel.PreRoundLobby)
        {
            if (ownsWaiter)
            {
                var target = IsCurrentBody(record.Body) ? record.Body : record.Waiter!.Value;
                _rescueGhosts.SpawnGhost((record.OwnerMind!.Value, mind), target);
            }
            else if (record.OwnerMind is { } ownerId && TryComp<MindComponent>(ownerId, out var actual) &&
                     actual.UserId == record.OwnerUser && actual.VisitingEntity == null &&
                     (actual.OwnedEntity == null || actual.OwnedEntity == record.Waiter) &&
                     (record.OwnerUser == null ||
                      _mind.TryGetMind(record.OwnerUser.Value, out var registered, out _) && registered == ownerId))
            {
                if (IsCurrentBody(record.Body))
                    _rescueGhosts.SpawnGhost((ownerId, actual), record.Body);
                else
                    _rescueGhosts.SpawnGhost((ownerId, actual));
            }
        }

        PublishNotice(record, phase);
        DisposeWaiter(record);
    }

    public bool TryDeclineCapturedOwner(ICommonSession session, long serial)
    {
        if (session.Status != SessionStatus.InGame ||
            !_rescuePlayers.TryGetSessionById(session.UserId, out var current) || current != session ||
            !_rescueNotices.TryGetValue(session.UserId, out var notice) || notice.Serial != serial)
            return false;

        var record = _captures.Values.FirstOrDefault(c =>
            c.OwnerPending && !c.Busy && c.OwnerUser == session.UserId && c.Serial == serial);
        if (record == null || !StillOwnsWaiter(record, out _) ||
            session.AttachedEntity != record.Waiter ||
            !TryComp<ActorComponent>(record.Waiter, out var actor) || actor.PlayerSession != session)
            return false;

        EndOwnerRescue(record, HeadcrabRescuePhase.Declined);
        if (record.Released)
            _captures.Remove(record.Body);
        return true;
    }

    public bool TryGetCapturedOwnerState(ICommonSession session, out HeadcrabRescuePhase phase)
    {
        if (_rescueNotices.TryGetValue(session.UserId, out var notice))
        {
            phase = notice.Phase;
            return true;
        }

        phase = default;
        return false;
    }

    private HeadcrabRescuePhase CurrentPhase(CaptureRecord record) =>
        record.Released ? HeadcrabRescuePhase.PendingRevive :
        _mobState.IsDead(record.Body) ? HeadcrabRescuePhase.PendingDead :
        HeadcrabRescuePhase.PendingAttached;

    private void PublishNotice(CaptureRecord record, HeadcrabRescuePhase phase)
    {
        if (record.OwnerUser is not { } user)
            return;

        if (_rescueNotices.TryGetValue(user, out var existing) && existing.Serial > record.Serial)
            return;

        if (!_rescueNotices.TryGetValue(user, out var notice) || notice.Serial != record.Serial)
        {
            if (notice?.Ui is { ClosedForSession: false } old && old.Player.Status == SessionStatus.InGame)
                old.Close();

            _rescueNotices[user] = new RescueNotice(record.Serial, phase);
            return;
        }

        if (notice.Phase == phase)
            return;

        notice.Phase = phase;
        if (notice.Ui is { ClosedForSession: false } ui && ui.Player.Status == SessionStatus.InGame)
            ui.SetPhase(phase);
        else
            notice.Ui = null;
    }

    private static bool IsPendingPhase(HeadcrabRescuePhase phase) =>
        phase is HeadcrabRescuePhase.PendingAttached or HeadcrabRescuePhase.PendingDead or HeadcrabRescuePhase.PendingRevive;

    private void UpdateRescueNotices()
    {
        foreach (var (user, notice) in _rescueNotices.ToArray())
        {
            if (!_rescuePlayers.TryGetSessionById(user, out var session) ||
                session.Status != SessionStatus.InGame || session.AttachedEntity == null)
                continue;

            if (notice.Ui != null && notice.Ui.Player == session &&
                (!notice.Ui.ClosedForSession || !IsPendingPhase(notice.Phase)))
                continue;

            if (notice.Phase == HeadcrabRescuePhase.Rescued)
                continue;

            var ui = new HeadcrabRescueEui(this, notice.Serial, notice.Phase);
            notice.Ui = ui;
            _rescueEuis.OpenEui(ui, session);
        }
    }

    private void UpdateRescues()
    {
        foreach (var record in _captures.Values.ToArray())
        {
            if (record.Busy)
                continue;

            var body = record.Body;
            if (!IsCurrentBody(body))
            {
                if (!TerminatingOrDeleted(body) && !EntityManager.IsQueuedForDeletion(body) && !record.Released)
                    ReleaseCapture(record, false);
                else
                    EndOwnerRescue(record, HeadcrabRescuePhase.Lost);

                _captures.Remove(body);
                continue;
            }

            if (record.OwnerPending && !StillOwnsWaiter(record, out _))
            {
                EndOwnerRescue(record, HeadcrabRescuePhase.Lost);
            }

            if (record.OwnerPending && record.Waiter is { } waiter)
            {
                var coords = _transform.GetMoverCoordinates(body);
                if (coords.IsValid(EntityManager) && Transform(waiter).Coordinates != coords)
                    _transform.SetCoordinates(waiter, coords);
            }

            if (!record.Released)
            {
                if (!HasComp<HeadcrabCapturedComponent>(body) ||
                    record.Helmet is not { } helmet || TerminatingOrDeleted(helmet) ||
                    EntityManager.IsQueuedForDeletion(helmet) ||
                    !_inventory.TryGetSlotEntity(body, "head", out var actual) || actual != helmet)
                {
                    ReleaseCapture(record, true);
                    continue;
                }

                if (record.OwnerPending && _mind.TryGetMind(body, out var occupant, out _) &&
                    occupant != record.CrabMind)
                    EndOwnerRescue(record, HeadcrabRescuePhase.Lost);

                if (record.OwnerPending)
                    PublishNotice(record, CurrentPhase(record));
            }
            else
            {
                if (record.OwnerPending && !BodyFree(body))
                    EndOwnerRescue(record, HeadcrabRescuePhase.Lost);
                else if (record.OwnerPending && !_mobState.IsDead(body))
                    ReturnOwner(record);

                if (!record.OwnerPending)
                    _captures.Remove(body);
            }
        }

        UpdateRescueNotices();
    }

    private void ClearRescues()
    {
        foreach (var record in _captures.Values)
            RestoreWaitingFlags(record);
        foreach (var notice in _rescueNotices.Values)
        {
            if (notice.Ui is { ClosedForSession: false } ui && ui.Player.Status == SessionStatus.InGame)
                ui.Close();
        }

        _captures.Clear();
        _rescueNotices.Clear();
    }

    private void RestoreCaptureEffects(CaptureRecord record, bool rollback)
    {
        var body = record.Body;
        if (!IsCurrentBody(body))
            return;

        if (record.Applied)
        {
            foreach (var organ in _rescueBodySystem.EnumerateOrgans<HandOrganComponent>(body).ToArray())
            {
                if (record.RemovedHands.Contains(organ.Comp2.HandID))
                    _hands.AddHand(body, organ.Comp2.HandID, organ.Comp2.Data);
            }

            if (TryComp<NightVisionComponent>(body, out var vision) &&
                ReferenceEquals(vision, record.AppliedVision) && vision.LightingColor == CaptureLighting)
            {
                if (ReferenceEquals(vision, record.OriginalVision))
                {
                    vision.LightingColor = record.OriginalLighting;
                    Dirty(body, vision);
                }
                else if (record.OriginalVision == null)
                    RemComp<NightVisionComponent>(body);
            }

            if (!record.OriginalFactions.Contains(XenFaction))
                _factionSystem.RemoveFaction(body, XenFaction);
            _factionSystem.AddFactions(body, record.OriginalFactions);
        }

        RestoreStashedItems(record);
        if (rollback)
            RestoreSecurityEntitlement(record);
    }

    private void RestoreStashedItems(CaptureRecord record)
    {
        if (!_containers.TryGetContainer(record.Body, CapturedItemsContainer, out var stash))
            return;

        foreach (var item in stash.ContainedEntities.ToArray())
        {
            if (TerminatingOrDeleted(item) || EntityManager.IsQueuedForDeletion(item) ||
                !_containers.Remove(item, stash, force: true))
                continue;

            if (!record.StashedItems.TryGetValue(item, out var slot))
                continue;

            if (slot.Hand)
            {
                if (!_hands.TryGetHeldItem(record.Body, slot.Slot, out _))
                    _hands.TryPickup(record.Body, item, slot.Slot, checkActionBlocker: false, animate: false);
            }
            else if (_inventory.TryGetSlotContainer(record.Body, slot.Slot, out var container, out _) &&
                     container.ContainedEntity == null)
                _inventory.TryEquip(record.Body, item, slot.Slot, silent: true);
        }

        _containers.EmptyContainer(stash, force: true);
    }

    private void RestoreSecurityEntitlement(CaptureRecord record)
    {
        if (record.OwnerMind is not { } owner ||
            !_mind.TryGetMind(record.Body, out var actual, out _) || owner != actual ||
            !_rescueJobs.MindTryGetJobId(owner, out var job) || job != record.OriginalJob)
            return;

        if (record.ReceiverAction is { } receiver && !HasComp<SecurityOrderReceiverComponent>(record.Body))
        {
            var comp = EnsureComp<SecurityOrderReceiverComponent>(record.Body);
            comp.MapAction = receiver;
            if (record.CommanderAction == null)
                _actions.AddAction(record.Body, ref comp.MapActionEntity, comp.MapAction);
        }

        if (record.CommanderAction is { } commander && !HasComp<SecurityCommanderComponent>(record.Body))
        {
            var comp = EnsureComp<SecurityCommanderComponent>(record.Body);
            comp.Action = commander;
            _actions.AddAction(record.Body, ref comp.ActionEntity, comp.Action);
        }
    }
}

[RegisterComponent]
public sealed partial class HeadcrabRescueObserverComponent : Component;
