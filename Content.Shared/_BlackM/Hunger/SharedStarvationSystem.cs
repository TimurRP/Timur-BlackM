using Content.Shared.Body.Events;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;

namespace Content.Shared._BlackM.Hunger;

public abstract partial class SharedStarvationSystem : EntitySystem
{
    [Dependency] private SatiationSystem _satiation = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<StarvationComponent, MetabolismExclusionEvent>(OnMetabolismExclusion);
    }

    public float GetSeverity(Entity<StarvationComponent, SatiationComponent?> entity)
    {
        if (!Resolve(entity.Owner, ref entity.Comp2, false))
            return 0f;

        var comp = entity.Comp2;
        var type = entity.Comp1.Satiation;
        if (comp.GetOrNull(type) is not { } satiation ||
            !ProtoMan.Resolve(satiation.Prototype, out var proto) ||
            proto.GetValueOrNull(entity.Comp1.Threshold) is not { } threshold ||
            threshold <= 0 ||
            _satiation.GetValueOrNull((entity.Owner, comp), type) is not { } value)
        {
            return 0f;
        }

        return Math.Clamp(1f - value / threshold, 0f, 1f);
    }

    private static void OnMetabolismExclusion(Entity<StarvationComponent> entity, ref MetabolismExclusionEvent args)
    {
        args.Reagents.Add(new ReagentId(entity.Comp.Reagent.Id, null));
    }
}
