using Content.Server.StationEvents.Events;
using Content.Shared.GameTicking.Components;
using Content.Shared.Station.Components;

namespace Content.Server._BlackM.Events.Fog;

public sealed partial class ComplexFogRule : StationEventSystem<ComplexFogRuleComponent>
{
    [Dependency] private ComplexFogSystem _fog = default!;

    protected override void Started(Entity<ComplexFogRuleComponent, GameRuleComponent> ent, ref GameRuleStartedEvent args)
    {
        base.Started(ent, ref args);
        var component = ent.Comp1;

        component.AffectedEntities.Clear();

        if (!Station.TryGetRandomStation<StationEventEligibleComponent>(out var station) || !TryComp<StationDataComponent>(station, out var data))
            return;

        foreach (var grid in data.Grids)
        {
            if (Deleted(grid))
                continue;

            if (component.AffectedEntities.Add(grid))
                _fog.StartFog(grid, component.FadeInTime, component.Density, component.Color);

            if (!component.IncludeMaps || Transform(grid).MapUid is not { } map)
                continue;

            if (component.AffectedEntities.Add(map))
                _fog.StartFog(map, component.FadeInTime, component.Density, component.Color);
        }
    }

    protected override void Ended(Entity<ComplexFogRuleComponent> ent, ref GameRuleEndedEvent args)
    {
        base.Ended(ent, ref args);
        var component = ent.Comp;

        foreach (var affected in component.AffectedEntities)
        {
            _fog.StopFog(affected, component.FadeOutTime);
        }

        component.AffectedEntities.Clear();
    }
}
