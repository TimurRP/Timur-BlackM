using Content.Shared._BlackM.Resin;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.Resin;

[RegisterComponent]
public sealed partial class BlackMResinSourceComponent : Component;

[RegisterComponent]
public sealed partial class BlackMResinCollectorComponent : Component
{
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(2);

    [DataField]
    public EntityUid? Processing;
}

public sealed partial class BlackMResinSystem : EntitySystem
{
    private static readonly EntProtoId Resin = "BlackMResin";
    private static readonly SoundPathSpecifier HarvestSound = new("/Audio/_BlackM/Fabricator/collect.ogg");
    private static readonly AudioParams HarvestAudio = AudioParams.Default.WithMaxDistance(6f).WithReferenceDistance(1.5f);

    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BlackMResinCollectorComponent, AfterInteractEvent>(OnInteract);
        SubscribeLocalEvent<BlackMResinCollectorComponent, BlackMResinHarvestDoAfterEvent>(OnHarvest);
        SubscribeLocalEvent<BlackMResinDissolvingComponent, ComponentShutdown>(OnDissolveEnd);
    }

    private bool IsCorpse(EntityUid target)
    {
        return !TerminatingOrDeleted(target) &&
               !EntityManager.IsQueuedForDeletion(target) &&
               HasComp<BlackMResinSourceComponent>(target) &&
               _mobs.IsDead(target) &&
               !_containers.IsEntityInContainer(target);
    }

    private bool CanHarvest(Entity<BlackMResinCollectorComponent> tool, EntityUid user, EntityUid target)
    {
        return tool.Comp.Processing == null &&
               IsCorpse(target) &&
               !HasComp<BlackMResinDissolvingComponent>(target) &&
               _hands.GetActiveItem(user) == tool.Owner &&
               _interaction.CanAccess(user, target) &&
               _interaction.InRangeUnobstructed(user, target);
    }

    private void OnInteract(Entity<BlackMResinCollectorComponent> tool, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        if (!IsCorpse(target))
        {
            _popup.PopupEntity(Loc.GetString("blackm-resin-needs-corpse"), args.User, args.User);
            return;
        }

        args.Handled = true;
        if (!CanHarvest(tool, args.User, target))
            return;

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User,
            tool.Comp.Delay, new BlackMResinHarvestDoAfterEvent(), tool, target, tool)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnDamage = true,
            CancelDuplicate = false,
            DuplicateCondition = DuplicateConditions.SameEvent,
        });
    }

    private void OnHarvest(Entity<BlackMResinCollectorComponent> tool, ref BlackMResinHarvestDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target ||
            !CanHarvest(tool, args.User, target))
            return;

        args.Handled = true;
        var dissolve = AddComp<BlackMResinDissolvingComponent>(target);
        dissolve.EndTime = _timing.CurTime + BlackMResinDissolvingComponent.Duration;
        dissolve.Collector = tool.Owner;
        Dirty(target, dissolve);
        tool.Comp.Processing = target;
        _appearance.SetData(tool.Owner, BlackMResinVisuals.Full, true);
    }

    private void OnDissolveEnd(Entity<BlackMResinDissolvingComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Collector is not { } tool || TerminatingOrDeleted(tool) ||
            !TryComp<BlackMResinCollectorComponent>(tool, out var collector) || collector.Processing != ent.Owner)
            return;

        collector.Processing = null;
        _appearance.SetData(tool, BlackMResinVisuals.Full, false);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        var dropping = EntityQueryEnumerator<BlackMResinEmergingComponent>();
        while (dropping.MoveNext(out var resin, out var drop))
        {
            if (now >= drop.EndTime)
                RemCompDeferred<BlackMResinEmergingComponent>(resin);
        }

        var dissolving = EntityQueryEnumerator<BlackMResinDissolvingComponent>();
        while (dissolving.MoveNext(out var uid, out var dissolve))
        {
            if (!IsCorpse(uid))
            {
                RemCompDeferred<BlackMResinDissolvingComponent>(uid);
                continue;
            }

            if (now < dissolve.EndTime)
                continue;

            var result = SpawnAtPosition(Resin, Transform(uid).Coordinates);
            _stacks.SetCount((result, null), _random.Next(1, 6));
            var animation = AddComp<BlackMResinEmergingComponent>(result);
            animation.EndTime = now + BlackMResinEmergingComponent.Duration;
            Dirty(result, animation);
            _audio.PlayPvs(HarvestSound, result, HarvestAudio);
            _inventory.DropAllEntitiesInHandOrInventory(uid);
            QueueDel(uid);
        }
    }
}
