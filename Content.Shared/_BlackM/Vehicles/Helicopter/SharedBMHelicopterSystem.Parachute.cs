using Content.Shared.Interaction.Events;
using Content.Shared.Projectiles;
using Content.Shared.Pulling.Events;
using Robust.Shared.Physics.Events;

namespace Content.Shared._BlackM.Vehicles.Helicopter;

public abstract partial class SharedBMHelicopterSystem
{
    private void InitializeParachute()
    {
        SubscribeLocalEvent<BMParachutingComponent, PreventCollideEvent>(OnParachutePreventCollide);
        SubscribeLocalEvent<BMParachutingComponent, InteractionAttemptEvent>(OnParachuteInteract);
        SubscribeLocalEvent<BMParachutingComponent, AttackAttemptEvent>(OnParachuteAttack);
        SubscribeLocalEvent<BMParachutingComponent, GettingInteractedWithAttemptEvent>(OnParachuteInteracted);
        SubscribeLocalEvent<BMParachutingComponent, BeingPulledAttemptEvent>(OnParachutePulled);
    }

    public static float GetParachuteProgress(BMParachutingComponent chute, TimeSpan now)
    {
        if (chute.Duration <= 0f)
            return 1f;

        return Math.Clamp((float) (now - chute.Start).TotalSeconds / chute.Duration, 0f, 1f);
    }

    public static float GetParachuteHeight(BMParachutingComponent chute, TimeSpan now)
    {
        var p = GetParachuteProgress(chute, now);
        const float freefall = 0.12f;
        const float freefallShare = 0.25f;
        float fall;
        if (p < freefall)
        {
            var f = p / freefall;
            fall = freefallShare * f * f;
        }
        else
        {
            fall = freefallShare + (1f - freefallShare) * (p - freefall) / (1f - freefall);
        }

        return chute.Height * (1f - Math.Clamp(fall, 0f, 1f));
    }

    public static float GetCanopyOpen(BMParachutingComponent chute, TimeSpan now)
    {
        var elapsed = (float) (now - chute.Start).TotalSeconds;
        var openAt = chute.Duration * 0.12f;
        return Ease((elapsed - openAt * 0.4f) / Math.Max(0.15f, openAt));
    }

    private void OnParachutePreventCollide(Entity<BMParachutingComponent> ent, ref PreventCollideEvent args)
    {
        if (args.Cancelled || ent.Comp.Landed)
            return;

        if (HasComp<ProjectileComponent>(args.OtherEntity))
            return;

        args.Cancelled = true;
    }

    private void OnParachuteInteract(Entity<BMParachutingComponent> ent, ref InteractionAttemptEvent args)
    {
        if (!ent.Comp.Landed)
            args.Cancelled = true;
    }

    private void OnParachuteAttack(EntityUid uid, BMParachutingComponent comp, AttackAttemptEvent args)
    {
        if (!comp.Landed)
            args.Cancel();
    }

    private void OnParachuteInteracted(Entity<BMParachutingComponent> ent, ref GettingInteractedWithAttemptEvent args)
    {
        if (!ent.Comp.Landed)
            args.Cancelled = true;
    }

    private void OnParachutePulled(EntityUid uid, BMParachutingComponent comp, BeingPulledAttemptEvent args)
    {
        if (!comp.Landed)
            args.Cancel();
    }
}
