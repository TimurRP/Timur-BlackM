using Content.Shared.Damage.Components;

namespace Content.Shared.Damage.Systems;

public partial class SharedStaminaSystem
{
    internal void SpendSprintStamina(Entity<StaminaComponent> ent, float amount)
    {
        if (amount <= 0f || ent.Comp.Critical || ent.Comp.StaminaDamage + amount >= ent.Comp.CritThreshold)
            return;

        ent.Comp.StaminaDamage += amount;
        var cooldown = Timing.CurTime + TimeSpan.FromSeconds(ent.Comp.Cooldown);
        if (ent.Comp.NextUpdate < cooldown)
            ent.Comp.NextUpdate = cooldown;

        EnsureComp<ActiveStaminaComponent>(ent);
        AdjustStatus(ent.Owner);
        UpdateStaminaVisuals(ent);
        Dirty(ent);
    }
}
