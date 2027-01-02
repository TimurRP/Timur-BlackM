using Content.Shared._BlackM.Hunger;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.Hunger;

public sealed partial class StarvationSystem : SharedStarvationSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SatiationSystem _satiation = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<StarvationComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<StarvationComponent, SatiationUpdateEvent>(OnSatiationUpdate);
        SubscribeLocalEvent<StarvationComponent, ComponentShutdown>(OnShutdown);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<StarvationComponent, SatiationComponent>();
        while (query.MoveNext(out var uid, out var hunger, out var satiation))
        {
            if (now < hunger.NextUpdate)
                continue;

            hunger.NextUpdate = now + hunger.UpdateInterval;

            if (_mobState.IsDead(uid))
                continue;

            UpdatePopups((uid, hunger, satiation));

            if (!TryComp<BloodstreamComponent>(uid, out var bloodstream))
                continue;

            var severity = GetSeverity((uid, hunger, satiation));
            var steps = MathF.Ceiling(severity * (hunger.MaxReagent / hunger.ReagentStep).Float());
            var desired = FixedPoint2.Min(hunger.MaxReagent, hunger.ReagentStep * steps);
            SetReagent((uid, hunger, bloodstream), desired);
        }
    }

    private void UpdatePopups(Entity<StarvationComponent, SatiationComponent> entity)
    {
        if (_satiation.GetValueOrNull((entity.Owner, entity.Comp2), entity.Comp1.Satiation) is not { } value)
            return;

        StarvationPopup? reached = null;
        var stage = 0;
        foreach (var popup in entity.Comp1.Popups)
        {
            if (value > popup.Threshold)
                continue;

            stage++;
            if (reached == null || popup.Threshold < reached.Threshold)
                reached = popup;
        }

        var previous = entity.Comp1.PopupStage;
        entity.Comp1.PopupStage = stage;

        if (previous < 0 || stage <= previous || reached == null)
            return;

        _popup.PopupEntity(Loc.GetString(reached.Message), entity.Owner, entity.Owner, reached.Type);
    }

    private void OnMapInit(Entity<StarvationComponent> entity, ref MapInitEvent args)
    {
        entity.Comp.NextUpdate = _timing.CurTime + entity.Comp.UpdateInterval;
    }

    private void OnSatiationUpdate(Entity<StarvationComponent> entity, ref SatiationUpdateEvent args)
    {
        if (args.Type == entity.Comp.Satiation)
            entity.Comp.NextUpdate = _timing.CurTime;
    }

    private void OnShutdown(Entity<StarvationComponent> entity, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(entity.Owner) && TryComp<BloodstreamComponent>(entity.Owner, out var bloodstream))
            SetReagent((entity.Owner, entity.Comp, bloodstream), FixedPoint2.Zero);
    }

    private void SetReagent(Entity<StarvationComponent, BloodstreamComponent> entity, FixedPoint2 desired)
    {
        Entity<SolutionComponent>? blood = null;
        if (!_solutions.ResolveSolution(entity.Owner, entity.Comp2.BloodSolutionName, ref blood, out var solution))
            return;

        var reagent = entity.Comp1.Reagent;
        var existing = solution.GetTotalPrototypeQuantity(reagent);
        if (existing > desired)
            _solutions.RemoveReagent(blood.Value, reagent.Id, existing - desired);
        else if (desired > existing)
            _solutions.TryAddReagent(blood.Value, reagent.Id, desired - existing);
    }
}
