using System.Linq;
using Content.Server._BlackM.Headcrab;
using Content.Shared._BlackM.Headcrab;
using Content.Shared._BlackM.Medical;
using Content.Shared._BlackM.Zombies;
using Content.Shared.ActionBlocker;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Roles.Jobs;
using Content.Shared.Standing;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.Surgery;

public sealed partial class SurgerySystem : EntitySystem
{
    [Dependency] private HeadcrabSystem _headcrabs = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    private const SurgeryUiKey Key = SurgeryUiKey.Key;
    private const float Range = 1.6f;
    private const int TotalSteps = 6;
    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(0.12);
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(50);
    private static readonly TimeSpan TerminalDisplay = TimeSpan.FromSeconds(4);
    private static readonly AudioParams StepAudio = AudioParams.Default.WithVolume(-8f)
        .WithMaxDistance(5f).WithReferenceDistance(1.5f);
    private static readonly SoundSpecifier PreparationSound = new SoundPathSpecifier("/Audio/_BlackM/Surgery/scalpel.ogg");
    private static readonly SoundSpecifier ExposureSound = new SoundPathSpecifier("/Audio/_BlackM/Surgery/retractor.ogg");
    private static readonly SoundSpecifier UnfastenSound = new SoundPathSpecifier("/Audio/_BlackM/Surgery/drill.ogg");
    private static readonly SoundSpecifier SeparateSound = new SoundPathSpecifier("/Audio/_BlackM/Surgery/saw.ogg");
    private static readonly SoundSpecifier NeutralizeSound = new SoundPathSpecifier("/Audio/_BlackM/Surgery/cautery.ogg");
    private static readonly SoundSpecifier ExtractionSound = new SoundPathSpecifier("/Audio/_BlackM/Surgery/hemostat.ogg");

    private readonly Dictionary<EntityUid, Session> _patients = new();
    private readonly Dictionary<EntityUid, Session> _operators = new();
    private TimeSpan _nextTick;
    private int _revision;

    private sealed class Session(EntityUid patient, EntityUid surgeon, EntityUid surgeonMind, NetUserId surgeonUser, long episode)
    {
        public readonly EntityUid Patient = patient;
        public readonly EntityUid Surgeon = surgeon;
        public readonly EntityUid SurgeonMind = surgeonMind;
        public readonly NetUserId SurgeonUser = surgeonUser;
        public readonly long Episode = episode;
        public SurgeryStage Stage = SurgeryStage.Preparation;
        public int Revision;
        public int Step;
        public bool PatientDamaged;
        public bool Busy;
        public bool Starting;
        public bool CanExecute;
        public EntityUid? StepTool;
        public DoAfterId? Pending;
        public EntityCoordinates PatientPosition;
        public EntityCoordinates SurgeonPosition;
        public TimeSpan PhaseStart;
        public TimeSpan PhaseEnd;
        public TimeSpan LastAction;
        public string StatusKey = "surgery-server-ready";
        public bool Terminal => Stage is SurgeryStage.Completed or SurgeryStage.Failed;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => ClearSessions());
        SubscribeLocalEvent<HeadcrabCapturedComponent, GetVerbsEvent<Verb>>(OnHeadcrabVerb);
        SubscribeLocalEvent<SurgeryUiComponent, SurgeryPreparationDoAfterEvent>(OnStepCompleted);
        SubscribeLocalEvent<SurgeryUiComponent, DamageDealtEvent>(OnPatientDamage);
        SubscribeLocalEvent<SurgeryOperatorComponent, DamageDealtEvent>(OnOperatorDamage);
        SubscribeLocalEvent<SurgeryUiComponent, ComponentShutdown>(OnPatientShutdown);
        SubscribeLocalEvent<SurgeryOperatorComponent, ComponentShutdown>(OnOperatorShutdown);
        Subs.BuiEvents<SurgeryUiComponent>(Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnOpened);
            subs.Event<BoundUIClosedEvent>(OnClosed);
            subs.Event<SurgeryActionMessage>(OnAction);
        });
    }

    private void ClearSessions()
    {
        foreach (var session in _patients.Values.ToArray())
            End(session);
    }

    private void OnHeadcrabVerb(Entity<HeadcrabCapturedComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        var patient = ent.Owner;
        var surgeon = args.User;
        if (!args.CanAccess || !args.CanInteract || !CanOperate(patient, surgeon, out _, out _) ||
            !_headcrabs.TryGetCapturedRescueEpisode(patient, out _) || ActiveTool(surgeon, SurgeryTool.Scalpel) == null)
            return;

        var occupied = _patients.ContainsKey(patient) || _operators.ContainsKey(surgeon);
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("surgery-server-verb-headcrab"),
            Disabled = occupied,
            Message = occupied ? Loc.GetString("surgery-server-occupied") : null,
            Act = () => Begin(patient, surgeon),
        });
    }

    private bool AlivePatient(EntityUid patient) => _mobs.IsAlive(patient) || _mobs.IsCritical(patient);

    private bool CanOperate(EntityUid patient, EntityUid surgeon, out EntityUid mindId, out NetUserId userId)
    {
        mindId = default;
        userId = default;
        if (patient == surgeon || TerminatingOrDeleted(patient) || TerminatingOrDeleted(surgeon) ||
            EntityManager.IsQueuedForDeletion(patient) || EntityManager.IsQueuedForDeletion(surgeon) ||
            !(_mobs.IsDead(patient) || AlivePatient(patient) && _standing.IsDown(patient)) || !_mobs.IsAlive(surgeon) ||
            HasComp<HeadcrabCapturedComponent>(surgeon) || HasComp<XenInfectedVisualsComponent>(surgeon) ||
            !TryComp<ActorComponent>(surgeon, out var actor) ||
            actor.PlayerSession.Status != SessionStatus.InGame || actor.PlayerSession.AttachedEntity != surgeon ||
            !_minds.TryGetMind(surgeon, out mindId, out var mind) ||
            mind.IsVisitingEntity || mind.OwnedEntity != surgeon || mind.UserId != actor.PlayerSession.UserId ||
            !_jobs.MindHasJobWithId(mindId, "MedicalDoctor", "ChiefMedicalOfficer", "Brigmedic"))
            return false;

        userId = actor.PlayerSession.UserId;
        return _interaction.InRangeUnobstructed(surgeon, patient, Range) &&
               _interaction.CanAccess(surgeon, patient) &&
               _blocker.CanInteract(surgeon, patient) &&
               _blocker.CanComplexInteract(surgeon);
    }

    private EntityUid? ActiveTool(EntityUid surgeon, SurgeryTool tool)
    {
        if (_hands.GetActiveItem(surgeon) is not { } item || TerminatingOrDeleted(item) ||
            EntityManager.IsQueuedForDeletion(item) || !_blocker.CanUseHeldEntity(surgeon, item))
            return null;

        var prototype = MetaData(item).EntityPrototype?.ID;
        var matches = tool switch
        {
            SurgeryTool.Scalpel => prototype is "Scalpel" or "ScalpelAdvanced" or "ScalpelLaser",
            SurgeryTool.Hemostat => prototype == "Hemostat",
            SurgeryTool.Retractor => prototype == "Retractor",
            SurgeryTool.Drill => prototype == "Drill",
            SurgeryTool.Saw => prototype is "Saw" or "SawElectric" or "SawAdvanced",
            SurgeryTool.Cautery => prototype == "Cautery",
            _ => false,
        };

        return matches ? item : null;
    }

    private bool IsCurrent(Session session) =>
        _patients.TryGetValue(session.Patient, out var current) && ReferenceEquals(current, session);

    private bool Valid(Session session)
    {
        if (!CanOperate(session.Patient, session.Surgeon, out var mindId, out var userId) ||
            mindId != session.SurgeonMind || userId != session.SurgeonUser ||
            !_headcrabs.TryGetCapturedRescueEpisode(session.Patient, out var episode) ||
            episode != session.Episode ||
            session.PatientDamaged && AlivePatient(session.Patient))
            return false;

        session.PatientDamaged = false;
        return _transform.InRange(Transform(session.Patient).Coordinates, session.PatientPosition, 0.35f) &&
               _transform.InRange(Transform(session.Surgeon).Coordinates, session.SurgeonPosition, 0.35f);
    }

    private static SurgeryStage StageForStep(int step) => step switch
    {
        0 => SurgeryStage.Preparation,
        1 => SurgeryStage.Exposure,
        2 => SurgeryStage.Unfasten,
        3 => SurgeryStage.Separate,
        4 => SurgeryStage.Neutralize,
        5 => SurgeryStage.Extraction,
        >= TotalSteps => SurgeryStage.Completed,
        _ => SurgeryStage.Failed,
    };

    private static SurgeryTool RequiredTool(Session session) => session.Stage switch
    {
        SurgeryStage.Exposure => SurgeryTool.Retractor,
        SurgeryStage.Unfasten => SurgeryTool.Drill,
        SurgeryStage.Separate => SurgeryTool.Saw,
        SurgeryStage.Neutralize => SurgeryTool.Cautery,
        SurgeryStage.Extraction or SurgeryStage.Completed => SurgeryTool.Hemostat,
        _ => SurgeryTool.Scalpel,
    };

    private static string ToolStatus(SurgeryTool tool) => tool switch
    {
        SurgeryTool.Hemostat => "surgery-server-tool-hemostat",
        SurgeryTool.Retractor => "surgery-server-tool-retractor",
        SurgeryTool.Drill => "surgery-server-tool-drill",
        SurgeryTool.Saw => "surgery-server-tool-saw",
        SurgeryTool.Cautery => "surgery-server-tool-cautery",
        _ => "surgery-server-tool-scalpel",
    };

    private static string StepStatus(SurgeryStage stage) => stage switch
    {
        SurgeryStage.Exposure => "surgery-server-exposing",
        SurgeryStage.Unfasten => "surgery-server-unfastening",
        SurgeryStage.Separate => "surgery-server-separating",
        SurgeryStage.Neutralize => "surgery-server-neutralizing",
        SurgeryStage.Extraction => "surgery-server-extracting",
        _ => "surgery-server-preparing",
    };

    private static TimeSpan StepDelay(SurgeryStage stage) => TimeSpan.FromSeconds(stage switch
    {
        SurgeryStage.Exposure => 1.4,
        SurgeryStage.Unfasten => 1.7,
        SurgeryStage.Separate => 1.7,
        SurgeryStage.Neutralize => 1.4,
        SurgeryStage.Extraction => 1.8,
        _ => 1.4,
    });

    private void Begin(EntityUid patient, EntityUid surgeon)
    {
        if (_patients.ContainsKey(patient) || _operators.ContainsKey(surgeon))
        {
            _popup.PopupEntity(Loc.GetString("surgery-server-occupied"), patient, surgeon);
            return;
        }

        if (!CanOperate(patient, surgeon, out var mindId, out var userId) ||
            ActiveTool(surgeon, SurgeryTool.Scalpel) == null ||
            !_headcrabs.TryGetCapturedRescueEpisode(patient, out var episode))
            return;

        var now = _timing.CurTime;
        var session = new Session(patient, surgeon, mindId, userId, episode)
        {
            Revision = NextRevision(),
            LastAction = now,
            PhaseStart = now,
            PhaseEnd = now,
            PatientPosition = Transform(patient).Coordinates,
            SurgeonPosition = Transform(surgeon).Coordinates,
            CanExecute = true,
        };

        EnsureComp<SurgeryUiComponent>(patient);
        EnsureComp<SurgeryOperatorComponent>(surgeon);
        _patients.Add(patient, session);
        _operators.Add(surgeon, session);

        _ui.SetUi(patient, Key, new InterfaceData("SurgeryBoundUserInterface", Range));
        SendState(session);
        if (!_ui.TryOpenUi(patient, Key, surgeon))
        {
            End(session);
            return;
        }

        TryStartStep(session);
    }

    private void TryStartStep(Session session)
    {
        if (!IsCurrent(session) || session.Busy || session.Pending != null || session.Terminal)
            return;

        if (!Valid(session) || !_ui.IsUiOpen(session.Patient, Key, session.Surgeon))
        {
            Interrupt(session);
            return;
        }

        var required = RequiredTool(session);
        if (ActiveTool(session.Surgeon, required) is not { } item)
        {
            RefreshAvailability(session, true);
            SendState(session);
            return;
        }

        var now = _timing.CurTime;
        var delay = StepDelay(session.Stage);
        session.Revision = NextRevision();
        session.Busy = true;
        session.CanExecute = false;
        session.StepTool = item;
        session.LastAction = now;
        session.PhaseStart = now;
        session.PhaseEnd = now + delay;
        session.StatusKey = StepStatus(session.Stage);

        var args = new DoAfterArgs(EntityManager, session.Surgeon, delay,
            new SurgeryPreparationDoAfterEvent(session.Revision), session.Patient,
            target: session.Patient, used: item)
        {
            NeedHand = true,
            BreakOnHandChange = true,
            BreakOnDropItem = true,
            BreakOnDamage = true,
            BreakOnMove = true,
            CancelDuplicate = false,
            DistanceThreshold = Range,
        };

        var revision = session.Revision;
        session.Starting = true;
        var started = _doAfter.TryStartDoAfter(args, out var id);
        session.Starting = false;
        if (!IsCurrent(session) || !session.Busy || session.Revision != revision)
            return;
        if (started)
            session.Pending = id;
        else
            ResetStep(session, "surgery-server-step-cancelled");

        SendState(session);
    }

    private void OnStepCompleted(Entity<SurgeryUiComponent> ent, ref SurgeryPreparationDoAfterEvent args)
    {
        if (!_patients.TryGetValue(ent, out var session) || session.Terminal || !session.Busy ||
            (!session.Starting && (session.Pending == null || session.Pending != args.DoAfter.Id)) ||
            args.Revision != session.Revision || args.User != session.Surgeon ||
            args.Target != session.Patient || args.Used != session.StepTool)
            return;

        session.Starting = false;
        session.Pending = null;
        if (!Valid(session))
        {
            Interrupt(session);
            return;
        }

        if (args.Cancelled || args.Handled || ActiveTool(session.Surgeon, RequiredTool(session)) != session.StepTool ||
            !_ui.IsUiOpen(session.Patient, Key, session.Surgeon))
        {
            ResetStep(session, "surgery-server-step-cancelled");
            SendState(session);
            return;
        }

        args.Handled = true;
        session.Busy = false;
        session.StepTool = null;

        if (session.Step == TotalSteps - 1)
        {
            if (_headcrabs.TryReleaseCapturedBody(session.Patient, session.Episode))
            {
                PlayStepSound(session);
                session.Step++;
                Terminal(session, SurgeryStage.Completed, "surgery-server-complete");
            }
            else
                Terminal(session, SurgeryStage.Failed, "surgery-server-interrupted");

            return;
        }

        PlayStepSound(session);
        session.Step++;
        session.Stage = StageForStep(session.Step);
        session.LastAction = _timing.CurTime;
        session.PhaseStart = session.PhaseEnd = session.LastAction;
        RefreshAvailability(session, true);
        SendState(session);
    }

    private void PlayStepSound(Session session)
    {
        if (TerminatingOrDeleted(session.Patient))
            return;

        SoundSpecifier? sound = session.Stage switch
        {
            SurgeryStage.Preparation => PreparationSound,
            SurgeryStage.Exposure => ExposureSound,
            SurgeryStage.Unfasten => UnfastenSound,
            SurgeryStage.Separate => SeparateSound,
            SurgeryStage.Neutralize => NeutralizeSound,
            SurgeryStage.Extraction => ExtractionSound,
            _ => null,
        };

        if (sound == null)
            return;

        var audio = session.Stage is SurgeryStage.Unfasten or SurgeryStage.Separate
            ? StepAudio.WithVolume(-10f)
            : StepAudio;
        _audio.PlayPvs(sound, session.Patient, audio);
    }

    private void ResetStep(Session session, string status)
    {
        var pending = session.Pending;
        session.Pending = null;
        session.Busy = false;
        session.StepTool = null;
        session.PhaseStart = session.PhaseEnd = _timing.CurTime;
        session.LastAction = session.PhaseStart;
        RefreshAvailability(session, true, status);
        if (pending != null)
            _doAfter.Cancel(pending);
    }

    private void RefreshAvailability(Session session, bool force = false, string? status = null)
    {
        if (session.Busy || session.Terminal)
            return;

        var required = RequiredTool(session);
        var canExecute = ActiveTool(session.Surgeon, required) != null;
        if (!force && canExecute == session.CanExecute)
            return;

        session.CanExecute = canExecute;
        session.Revision = NextRevision();
        session.StatusKey = status ?? (canExecute ? "surgery-server-ready" : ToolStatus(required));
    }

    private void OnOpened(Entity<SurgeryUiComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (!_patients.TryGetValue(ent, out var session) || args.Actor != session.Surgeon)
            _ui.CloseUi(ent.Owner, Key, args.Actor);
    }

    private void OnClosed(Entity<SurgeryUiComponent> ent, ref BoundUIClosedEvent args)
    {
        if (_patients.TryGetValue(ent, out var session) && args.Actor == session.Surgeon)
            End(session);
    }

    private void OnPatientShutdown(Entity<SurgeryUiComponent> ent, ref ComponentShutdown args)
    {
        if (_patients.TryGetValue(ent, out var session))
            End(session);
    }

    private void OnOperatorShutdown(Entity<SurgeryOperatorComponent> ent, ref ComponentShutdown args)
    {
        if (_operators.TryGetValue(ent, out var session))
            End(session);
    }

    private void OnPatientDamage(Entity<SurgeryUiComponent> ent, ref DamageDealtEvent args)
    {
        if (args.InterruptsDoAfters && args.Damage.AnyPositive() &&
            _patients.TryGetValue(ent, out var session) && !session.Terminal && AlivePatient(session.Patient))
            session.PatientDamaged = true;
    }

    private void OnOperatorDamage(Entity<SurgeryOperatorComponent> ent, ref DamageDealtEvent args)
    {
        if (args.InterruptsDoAfters && args.Damage.AnyPositive() &&
            _operators.TryGetValue(ent, out var session) && !session.Terminal)
            Interrupt(session);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextTick)
            return;

        _nextTick = now + TickInterval;
        foreach (var session in _patients.Values.ToArray())
        {
            if (!IsCurrent(session))
                continue;

            if (session.Terminal)
            {
                if (now >= session.PhaseEnd)
                    End(session);
                continue;
            }

            if (now - session.LastAction >= IdleTimeout || !Valid(session) ||
                !_ui.IsUiOpen(session.Patient, Key, session.Surgeon))
            {
                Interrupt(session);
                continue;
            }

            if (session.Busy)
            {
                if (ActiveTool(session.Surgeon, RequiredTool(session)) != session.StepTool)
                    ResetStep(session, "surgery-server-step-cancelled");
            }
            else
                RefreshAvailability(session);

            SendState(session);
        }
    }

    private void OnAction(Entity<SurgeryUiComponent> ent, ref SurgeryActionMessage args)
    {
        if (!_patients.TryGetValue(ent, out var session) || session.Surgeon != args.Actor ||
            session.Terminal || session.Busy || args.Action != SurgeryAction.Continue ||
            !_ui.IsUiOpen(ent.Owner, Key, args.Actor) || session.Revision != args.Revision)
            return;

        TryStartStep(session);
    }

    private void Terminal(Session session, SurgeryStage stage, string status)
    {
        if (!IsCurrent(session))
            return;

        session.Stage = stage;
        session.Busy = false;
        session.CanExecute = false;
        session.Revision = NextRevision();
        session.StatusKey = status;
        session.PhaseStart = _timing.CurTime;
        session.PhaseEnd = session.PhaseStart + TerminalDisplay;
        SendState(session);
    }

    private void Interrupt(Session session)
    {
        if (!IsCurrent(session))
            return;

        if (!TerminatingOrDeleted(session.Patient) && !TerminatingOrDeleted(session.Surgeon))
            _popup.PopupEntity(Loc.GetString("surgery-server-interrupted"), session.Patient, session.Surgeon);
        End(session);
    }

    private void End(Session session)
    {
        if (!IsCurrent(session))
            return;

        _patients.Remove(session.Patient);
        _operators.Remove(session.Surgeon);
        if (session.Pending is { } id)
        {
            session.Pending = null;
            _doAfter.Cancel(id);
        }

        if (!TerminatingOrDeleted(session.Patient))
        {
            _ui.CloseUi(session.Patient, Key, session.Surgeon);
            _ui.SetUiState(session.Patient, Key, null);
        }
    }

    private int NextRevision() => unchecked(++_revision);

    private void SendState(Session session)
    {
        if (!IsCurrent(session) || TerminatingOrDeleted(session.Patient))
            return;

        var phase = (float) (_timing.CurTime.TotalSeconds * 2.4);
        var pulse = _mobs.IsDead(session.Patient) ? 0f : 86 + 6 * MathF.Sin(phase);

        _ui.SetUiState(session.Patient, Key, new SurgeryUiState(
            GetNetEntity(session.Patient), MetaData(session.Patient).EntityName, session.Stage,
            session.Revision, pulse, session.Step, TotalSteps, session.PhaseStart, session.PhaseEnd,
            RequiredTool(session), session.Busy, session.CanExecute, Loc.GetString(session.StatusKey)));
    }
}
