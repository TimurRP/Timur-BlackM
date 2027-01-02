using System.Linq;
using System.Numerics;
using Content.Server._BlackM.Kovak;
using Content.Server.Hands.Systems;
using Content.Shared._BlackM.Fabricator;
using Content.Shared._BlackM.Zombies;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.ActionBlocker;
using ItemSlotsSystem = Content.Shared.Containers.ItemSlots.ItemSlotsSystem;
using Content.Shared.Audio;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.UserInterface;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using static Content.Shared._BlackM.Fabricator.BlackMFabricatorComponent;

namespace Content.Server._BlackM.Fabricator;

public sealed partial class BlackMFabricatorSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private KovakScenarioSystem _scenario = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private ActivatableUISystem _activatable = default!;
    [Dependency] private SharedAmbientSoundSystem _ambient = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    private readonly HashSet<Entity<MobStateComponent>> _nearby = new();
    private const BlackMFabricatorUiKey Key = BlackMFabricatorUiKey.Key;
    private static readonly TimeSpan SensorInterval = TimeSpan.FromSeconds(0.2);
    private static readonly TimeSpan FeedbackInterval = TimeSpan.FromSeconds(0.25);
    private static readonly AudioParams FeedbackAudio = AudioParams.Default.WithMaxDistance(6f).WithReferenceDistance(1.5f);
    private static readonly EntProtoId Resin = "BlackMResin";
    private static readonly Vector2 OutputOffset = new(0f, -0.8f);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BlackMFabricatorComponent, MapInitEvent>(OnInit);
        SubscribeLocalEvent<BlackMFabricatorComponent, InteractUsingEvent>(OnInsert);
        SubscribeLocalEvent<BlackMFabricatorComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        Subs.BuiEvents<BlackMFabricatorComponent>(Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnOpened);
            subs.Event<BoundUIClosedEvent>(OnClosed);
            subs.Event<BlackMFabricatorMessage>(OnMessage);
        });
    }

    private void OnInit(Entity<BlackMFabricatorComponent> ent, ref MapInitEvent args)
    {
        _containers.EnsureContainer<ContainerSlot>(ent, ResinSlot);
        _containers.EnsureContainer<ContainerSlot>(ent, ItemSlot);
        Refresh(ent);
    }

    private ContainerSlot Slot(EntityUid uid, string id) => (ContainerSlot) _containers.GetContainer(uid, id);

    private EntityCoordinates OutputCoordinates(EntityUid uid)
    {
        var xform = Transform(uid);
        return xform.Coordinates.Offset(xform.LocalRotation.RotateVec(OutputOffset));
    }

    private EntityUid? Content(EntityUid uid, string id)
    {
        var item = Slot(uid, id).ContainedEntity;
        return item is { } target && !TerminatingOrDeleted(target) && !EntityManager.IsQueuedForDeletion(target)
            ? target
            : null;
    }

    private string? ItemId(EntityUid uid) =>
        Content(uid, ItemSlot) is { } item ? MetaData(item).EntityPrototype?.ID : null;

    private int ResinCount(EntityUid uid) =>
        Content(uid, ResinSlot) is { } stack && IsResin(stack) ? _stacks.GetCount(stack) : 0;

    private bool IsResin(EntityUid uid) =>
        MetaData(uid).EntityPrototype?.ID == Resin.Id && HasComp<StackComponent>(uid);

    private bool HasOperatorAccess(EntityUid machine, EntityUid actor) =>
        !HasComp<XenInfectedVisualsComponent>(actor) &&
        TryComp<AccessReaderComponent>(machine, out var reader) && _access.IsAllowed(actor, machine, reader);

    private bool CanUse(EntityUid machine, EntityUid actor)
    {
        return !TerminatingOrDeleted(actor) && HasOperatorAccess(machine, actor) && _mobs.IsAlive(actor) && HasComp<HandsComponent>(actor) &&
               _blocker.CanInteract(actor, machine) && _blocker.CanComplexInteract(actor) &&
               _interaction.InRangeUnobstructed(actor, machine) && _interaction.CanAccess(actor, machine);
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<BlackMFabricatorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (comp.Recipe != null && now >= comp.FinishTime)
                Finish((uid, comp));

            if (now < comp.NextCheck)
                continue;

            comp.NextCheck = now + SensorInterval;
            if (comp.Operator is { } user && !HasOperatorAccess(uid, user))
                _ui.CloseUi(uid, Key, user);

            var nearby = false;
            _nearby.Clear();
            _lookup.GetEntitiesInRange(xform.Coordinates, comp.SensorRange, _nearby, LookupFlags.Uncontained);
            foreach (var mob in _nearby)
            {
                if (!_mobs.IsAlive(mob.Owner, mob.Comp) || !HasComp<HandsComponent>(mob.Owner) ||
                    !_interaction.InRangeUnobstructed(mob.Owner, uid, comp.SensorRange))
                    continue;

                nearby = true;
                break;
            }

            if (comp.Nearby == nearby)
                continue;

            comp.Nearby = nearby;
            UpdatePhase((uid, comp));
        }
    }

    private void UpdatePhase(Entity<BlackMFabricatorComponent> ent)
    {
        var phase = ent.Comp.Recipe != null ? BlackMFabricatorPhase.Building
            : ent.Comp.Operator != null ? BlackMFabricatorPhase.Open
            : ent.Comp.Nearby ? BlackMFabricatorPhase.Sensor
            : BlackMFabricatorPhase.Off;
        _appearance.SetData(ent, BlackMFabricatorVisuals.Phase, phase);
        _ambient.SetAmbience(ent, phase is BlackMFabricatorPhase.Open or BlackMFabricatorPhase.Building);
    }

    private void PlayFeedback(EntityUid uid, SoundSpecifier? sound, ref TimeSpan nextSound)
    {
        if (_timing.CurTime < nextSound)
            return;

        nextSound = _timing.CurTime + FeedbackInterval;
        _audio.PlayPvs(sound, uid, FeedbackAudio);
    }

    private void Refresh(Entity<BlackMFabricatorComponent> ent)
    {
        UpdatePhase(ent);
        if (ent.Comp.Operator == null)
            return;

        _ui.SetUiState(ent.Owner, Key,
            new BlackMFabricatorState(ResinCount(ent), ItemId(ent), ent.Comp.Recipe, _scenario.IsCanonicalRound));
    }

    private void OnOpenAttempt(EntityUid uid, BlackMFabricatorComponent comp, ActivatableUIOpenAttemptEvent args)
    {
        var hasAccess = HasOperatorAccess(uid, args.User);
        if (hasAccess && comp.Recipe == null)
            return;

        args.Cancel();
        if (!args.Silent)
            _popup.PopupEntity(hasAccess
                ? Loc.GetString("blackm-fabricator-order-busy")
                : Loc.GetString(comp.AccessDeniedMessage), uid, args.User);
    }

    private void OnOpened(Entity<BlackMFabricatorComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (ent.Comp.Operator != null || ent.Comp.Recipe != null || !CanUse(ent.Owner, args.Actor))
        {
            _ui.CloseUi(ent.Owner, Key, args.Actor);
            return;
        }

        ent.Comp.Operator = args.Actor;
        PlayFeedback(ent, ent.Comp.OpenSound, ref ent.Comp.NextMotionSound);
        Refresh(ent);
    }

    private void OnClosed(Entity<BlackMFabricatorComponent> ent, ref BoundUIClosedEvent args)
    {
        if (ent.Comp.Operator != args.Actor || TerminatingOrDeleted(ent.Owner))
            return;

        ent.Comp.Operator = null;
        if (ent.Comp.Recipe != null)
        {
            Refresh(ent);
            return;
        }

        EntityUid? recipient = CanUse(ent.Owner, args.Actor) ? args.Actor : null;
        Return(ent.Owner, ItemSlot, recipient);
        Return(ent.Owner, ResinSlot, recipient);
        PlayFeedback(ent, ent.Comp.CloseSound, ref ent.Comp.NextMotionSound);
        Refresh(ent);
    }

    private void OnInsert(Entity<BlackMFabricatorComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !CanUse(ent.Owner, args.User))
            return;

        args.Handled = true;
        if (ent.Comp.Recipe != null)
        {
            _popup.PopupEntity(Loc.GetString("blackm-fabricator-order-busy"), ent, args.User);
            return;
        }

        if (!IsResin(args.Used) && !IsSupported(args.Used))
        {
            Denied(ent, args.User);
            return;
        }

        if (ent.Comp.Operator == null && _ui.TryOpenUi(ent.Owner, Key, args.User) && ent.Comp.Operator == args.User)
            _activatable.SetCurrentSingleUser(ent.Owner, args.User);

        if (ent.Comp.Operator != args.User || ent.Comp.Recipe != null || !TryInsert(ent, args.User, args.Used))
            Denied(ent, args.User);

        Refresh(ent);
    }

    private void Denied(EntityUid uid, EntityUid actor)
    {
        _popup.PopupEntity(Loc.GetString("blackm-fabricator-invalid"), uid, actor);
    }

    private bool IsSupported(EntityUid item)
    {
        var id = MetaData(item).EntityPrototype?.ID;
        if (id == null || HasComp<GunComponent>(item) && !id.Contains("BlackM", StringComparison.Ordinal))
            return false;

        return _prototypes.EnumeratePrototypes<BlackMFabricatorRecipePrototype>().Any(recipe => recipe.Accepts(id, _scenario.IsCanonicalRound));
    }

    private bool TryInsert(Entity<BlackMFabricatorComponent> ent, EntityUid actor, EntityUid item)
    {
        if (!_hands.CanDrop(actor, item) || EntityManager.IsQueuedForDeletion(item))
            return false;

        var inserted = IsResin(item)
            ? Content(ent, ResinSlot) is { } existing
                ? _stacks.TryMergeStacks(item, existing, out _)
                : _hands.TryDropIntoContainer(actor, item, Slot(ent, ResinSlot))
            : IsSupported(item) && _hands.TryDropIntoContainer(actor, item, Slot(ent, ItemSlot));

        if (inserted)
            PlayFeedback(ent, ent.Comp.LoadSound, ref ent.Comp.NextSlotSound);

        return inserted;
    }

    private bool Return(EntityUid uid, string slot, EntityUid? recipient)
    {
        if (Content(uid, slot) is not { } item ||
            !_containers.Remove(item, Slot(uid, slot), force: true, destination: OutputCoordinates(uid)))
            return false;

        if (recipient is { } actor)
            _hands.TryPickupAnyHand(actor, item);

        return true;
    }

    private void OnMessage(Entity<BlackMFabricatorComponent> ent, ref BlackMFabricatorMessage args)
    {
        var actor = args.Actor;
        if (ent.Comp.Operator != actor || ent.Comp.Recipe != null ||
            !_ui.IsUiOpen(ent.Owner, Key, actor) || !CanUse(ent.Owner, actor))
            return;

        switch (args.Action)
        {
            case BlackMFabricatorAction.Insert:
                if (!_hands.TryGetActiveItem(actor, out var held) || !TryInsert(ent, actor, held.Value))
                    Denied(ent.Owner, actor);
                break;
            case BlackMFabricatorAction.ReturnResin:
                if (Return(ent.Owner, ResinSlot, actor))
                    PlayFeedback(ent, ent.Comp.UnloadSound, ref ent.Comp.NextSlotSound);
                break;
            case BlackMFabricatorAction.ReturnItem:
                if (Return(ent.Owner, ItemSlot, actor))
                    PlayFeedback(ent, ent.Comp.UnloadSound, ref ent.Comp.NextSlotSound);
                break;
            case BlackMFabricatorAction.Fabricate:
                if (!TryRecipe(ent.Owner, args.Recipe, out var recipe))
                {
                    Denied(ent.Owner, actor);
                    break;
                }

                ent.Comp.Recipe = recipe.ID;
                ent.Comp.ReservedInput = Content(ent.Owner, ItemSlot);
                ent.Comp.ReservedResin = Content(ent.Owner, ResinSlot);
                ent.Comp.FinishTime = _timing.CurTime + TimeSpan.FromSeconds(recipe.BuildSeconds);
                _audio.PlayPvs(ent.Comp.FabricateSound, ent.Owner, FeedbackAudio);
                break;
        }

        Refresh(ent);
    }

    private bool TryRecipe(EntityUid uid, string? id, out BlackMFabricatorRecipePrototype recipe)
    {
        recipe = default!;
        return !string.IsNullOrEmpty(id) &&
               _prototypes.TryIndex<BlackMFabricatorRecipePrototype>(id, out recipe!) &&
               recipe.BuildSeconds > 0 && recipe.ResinCost > 0 && ResinCount(uid) >= recipe.ResinCost &&
               recipe.CanCraftWith(ItemId(uid), _scenario.IsCanonicalRound) &&
               _prototypes.TryIndex(recipe.Output, out var output) && !output.Abstract;
    }

    private EntityUid SpawnProduct(EntityUid machine, BlackMFabricatorRecipePrototype recipe)
    {
        var coordinates = OutputCoordinates(machine);
        if (!recipe.EmptyFirearm)
            return Spawn(recipe.Output, coordinates);

        var product = EntityManager.CreateEntityUninitialized(recipe.Output.Id, coordinates);
        if (_itemSlots.TryGetSlot(product, SharedGunSystem.MagazineSlot, out var magazine))
            magazine.StartingItem = null;
        if (_itemSlots.TryGetSlot(product, SharedGunSystem.ChamberSlot, out var chamber))
            chamber.StartingItem = null;

        EntityManager.InitializeAndStartEntity(product);
        return product;
    }

    private void Finish(Entity<BlackMFabricatorComponent> ent)
    {
        var uid = ent.Owner;
        var comp = ent.Comp;
        EntityUid? recipient = comp.Operator is { } user && _ui.IsUiOpen(uid, Key, user) && CanUse(uid, user)
            ? user
            : null;
        if (comp.ReservedResin is { } stack && Content(uid, ResinSlot) == stack &&
            Content(uid, ItemSlot) == comp.ReservedInput && TryRecipe(uid, comp.Recipe, out var recipe))
        {
            var product = SpawnProduct(uid, recipe);
            if (_stacks.TryUse(stack, recipe.ResinCost))
            {
                if (recipe.ResolveInput(_scenario.IsCanonicalRound) != null && comp.ReservedInput is { } input)
                {
                    if (!HasComp<BallisticAmmoProviderComponent>(input) &&
                        TryComp<ContainerManagerComponent>(input, out var manager))
                    {
                        foreach (var nested in _containers.GetAllContainers(input, manager))
                            _containers.EmptyContainer(nested, true, OutputCoordinates(uid));
                    }

                    QueueDel(input);
                }

                if (recipient is { } actor)
                    _hands.TryPickupAnyHand(actor, product);
                _audio.PlayPvs(comp.CompleteSound, uid, FeedbackAudio);
            }
            else
                QueueDel(product);
        }

        ClearOrder(comp);
        if (recipient == null)
        {
            Return(uid, ItemSlot, null);
            Return(uid, ResinSlot, null);
        }

        Refresh(ent);
    }

    private static void ClearOrder(BlackMFabricatorComponent comp)
    {
        comp.Recipe = null;
        comp.ReservedInput = null;
        comp.ReservedResin = null;
    }
}
