using Content.Shared._BlackM.Environment; // BlackM
using Robust.Shared.Prototypes;

namespace Content.Shared.EntityConditions.Conditions.Generic;

/// <summary>
/// Returns true if the entity is in space.
/// </summary>
public sealed partial class InSpaceConditionSystem : EntityConditionSystem<TransformComponent, InSpaceCondition>
{
    protected override void Condition(Entity<TransformComponent> entity, ref EntityConditionEvent<InSpaceCondition> args)
    {
        // BlackM
        args.Result = entity.Comp.GridUid == null
            && (!TryComp<NoSpaceComponent>(entity.Comp.MapUid, out var noSpace) || !noSpace.NoSpaceAmbience);
    }
}


/// <inheritdoc cref="EntityCondition"/>
public sealed partial class InSpaceCondition : EntityConditionBase<InSpaceCondition>
{
    public override string EntityConditionGuidebookText(IPrototypeManager prototype) => String.Empty;
}
