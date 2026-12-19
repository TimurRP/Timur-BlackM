using Content.Shared._BlackM.Hunger;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.Hunger;

public sealed partial class BlackMHungerSystem : EntitySystem
{
    public const string ReservoirId = "blackm-hunger-reservoir";
    public static readonly ProtoId<ReagentPrototype> Starvagen = "BlackMStarvagen";
    private static readonly EntProtoId Reservoir = "BlackMStarvagenReservoir";
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.5);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SatiationSystem _satiation = default!;
    [Dependency] private SharedBlackMHungerSystem _hunger = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    private TimeSpan _nextUpdate;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<HumanoidProfileComponent, SatiationUpdateEvent>(OnSatiationUpdate);
        SubscribeLocalEvent<BlackMHungerComponent, ExaminedEvent>(OnExamine);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextUpdate)
            return;

        _nextUpdate = now + Interval;

        var query = EntityQueryEnumerator<HumanoidProfileComponent, SatiationComponent, MobStateComponent>();
        while (query.MoveNext(out var uid, out _, out var satiation, out var mob))
        {
            UpdateFromHunger((uid, satiation), mob);
        }

        var affected = EntityQueryEnumerator<BlackMHungerComponent>();
        while (affected.MoveNext(out var uid, out _))
        {
            if (!HasComp<HumanoidProfileComponent>(uid) || !HasComp<SatiationComponent>(uid) || !HasComp<MobStateComponent>(uid))
                Clear(uid);
        }
    }

    private void OnSatiationUpdate(Entity<HumanoidProfileComponent> entity, ref SatiationUpdateEvent args)
    {
        if (args.Type == SatiationSystem.Hunger && !TerminatingOrDeleted(entity.Owner) &&
            TryComp<SatiationComponent>(entity.Owner, out var satiation) &&
            TryComp<MobStateComponent>(entity.Owner, out var mob))
        {
            UpdateFromHunger((entity.Owner, satiation), mob);
        }
    }

    private void UpdateFromHunger(Entity<SatiationComponent> entity, MobStateComponent mob)
    {
        if (TerminatingOrDeleted(entity.Owner))
            return;

        var hunger = _satiation.GetValueOrNull(entity, SatiationSystem.Hunger);
        var maximum = _satiation.GetMaximumValue(entity, SatiationSystem.Hunger);
        if (_mobState.IsDead(entity.Owner, mob) || hunger is not { } current ||
            maximum is not { } max || max <= 0 || current >= max * 0.5f)
        {
            Clear(entity.Owner);
            return;
        }

        var deficit = Math.Clamp(1f - current / (max * 0.5f), 0f, 1f);
        var desired = FixedPoint2.New(MathF.Ceiling(deficit * 48f) / 4f);
        var solution = GetReservoir(entity.Owner);
        if (solution is null)
        {
            var container = _containers.EnsureContainer<Container>(entity.Owner, ReservoirId);
            solution = _solutions.CreateSolution(Reservoir, container);
        }

        var reservoir = solution.Value;
        var existing = reservoir.Comp.Solution.GetTotalPrototypeQuantity(Starvagen);
        if (existing > desired)
            _solutions.RemoveReagent(reservoir, Starvagen.Id, existing - desired);
        else if (desired > existing)
            _solutions.TryAddReagent(reservoir, Starvagen.Id, desired - existing);

        var level = (byte) Math.Clamp((int) MathF.Ceiling(deficit * 3f), 1, 3);
        _hunger.SetDarkness((entity.Owner, EnsureComp<BlackMHungerComponent>(entity.Owner)), level);
    }

    private Entity<SolutionComponent>? GetReservoir(EntityUid uid)
    {
        if (!_containers.TryGetContainer(uid, ReservoirId, out var container))
            return null;

        foreach (var contained in container.ContainedEntities)
        {
            if (!TerminatingOrDeleted(contained) && TryComp<SolutionComponent>(contained, out var solution))
                return (contained, solution);
        }

        return null;
    }

    private void Clear(EntityUid uid)
    {
        if (TryComp<ContainerManagerComponent>(uid, out var manager) &&
            _containers.TryGetContainer(uid, ReservoirId, out var container, manager))
        {
            _containers.ShutdownContainer(container);
            Dirty(uid, manager);
        }

        RemComp<BlackMHungerComponent>(uid);
    }

    private void OnExamine(Entity<BlackMHungerComponent> entity, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || GetReservoir(entity.Owner) is not { } reservoir)
            return;

        var amount = reservoir.Comp.Solution.GetTotalPrototypeQuantity(Starvagen);
        if (amount > FixedPoint2.Zero)
        {
            args.PushText(Loc.GetString("blackm-hunger-examine",
                ("reagent", ProtoMan.Index(Starvagen).LocalizedName), ("amount", amount.Float())));
        }
    }
}
