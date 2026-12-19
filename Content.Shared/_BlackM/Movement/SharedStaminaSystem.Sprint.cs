using Content.Shared._BlackM.Movement;
using Content.Shared.Damage.Components;
using Robust.Shared.Physics.Components;

namespace Content.Shared.Damage.Systems;

public partial class SharedStaminaSystem
{
    private static readonly TimeSpan StaminaRecoveryInterval = TimeSpan.FromSeconds(1);

    private static bool UsesSprintRecovery(StaminaComponent stamina)
    {
        return stamina.SprintFatigueOnly && !stamina.Critical && !stamina.AfterCritical;
    }

    private bool IsMovingSprint(EntityUid uid)
    {
        return TryComp<PacedSprintComponent>(uid, out var sprint) && sprint.SprintActive == true &&
               TryComp<PhysicsComponent>(uid, out var body) && PacedSprintSystem.HasSprintVelocity(body);
    }

    internal bool SpendSprintStamina(Entity<StaminaComponent> ent, float amount)
    {
        if (amount <= 0f || ent.Comp.Critical || ent.Comp.StaminaDamage >= ent.Comp.CritThreshold)
            return false;

        var now = Timing.CurTime;
        if (ent.Comp.StaminaDamage <= 0f)
        {
            ent.Comp.SprintFatigueOnly = true;
            if (UsesSprintRecovery(ent.Comp) && ent.Comp.NextUpdate > now + StaminaRecoveryInterval)
                ent.Comp.NextUpdate = now;
        }

        ent.Comp.StaminaDamage = MathF.Min(ent.Comp.StaminaDamage + amount, ent.Comp.CritThreshold);
        if (!UsesSprintRecovery(ent.Comp))
        {
            var cooldown = now + TimeSpan.FromSeconds(ent.Comp.Cooldown);
            if (ent.Comp.NextUpdate < cooldown)
                ent.Comp.NextUpdate = cooldown;
        }

        EnsureComp<ActiveStaminaComponent>(ent);
        AdjustStatus(ent.Owner);
        UpdateStaminaVisuals(ent);
        Dirty(ent);
        return ent.Comp.StaminaDamage >= ent.Comp.CritThreshold;
    }
}
