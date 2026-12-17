using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Reflect;
using Robust.Shared.Audio;
using Robust.Shared.Random;

namespace Content.Shared._BlackM.Armor;

public sealed partial class StaminaRicochetArmorSystem
{
    public const float StaminaPerBulletStop = 35f;

    private static readonly SoundSpecifier BulletStopSound =
        new SoundPathSpecifier("/Audio/_BlackM/Armor/Kovak/BulletImpacts/bullet_stop.ogg");

    private void InitializeBallistic()
    {
        Subs.SubscribeWithRelay<StaminaBallisticArmorComponent, BulletStopAttemptEvent>(OnBallisticStopAttempt, baseEvent: false, held: false);
        Subs.SubscribeWithRelay<StaminaRicochetArmorComponent, BulletStopAttemptEvent>(OnLegacyBallisticStopAttempt, held: false);
        SubscribeLocalEvent<StaminaBallisticArmorComponent, ExaminedEvent>(OnExaminedBallistic);
    }

    private void OnBallisticStopAttempt(Entity<StaminaBallisticArmorComponent> ent, ref BulletStopAttemptEvent args)
    {
        if (!_net.IsServer || args.Stopped || !_random.Prob(Math.Clamp(ent.Comp.StopChance, 0f, 1f)))
            return;

        StopBullet(ent, ref args);
    }

    private void OnLegacyBallisticStopAttempt(Entity<StaminaRicochetArmorComponent> ent, ref BulletStopAttemptEvent args)
    {
        if (!_net.IsServer || args.Stopped ||
            HasComp<StaminaBallisticArmorComponent>(ent) ||
            !TryGetWearer(ent, out var wearer) || wearer != args.Target ||
            !TryComp<ReflectiveComponent>(args.Projectile, out var reflective) ||
            (ent.Comp.Reflects & reflective.Reflective & ReflectType.NonEnergy) == 0)
            return;

        if (!_random.Prob(GetRicochetChance(ent.Comp, wearer)))
        {
            OnPenetrated(ent.Comp, wearer);
            return;
        }

        StopBullet(ent, ref args);
    }

    private void StopBullet(EntityUid armor, ref BulletStopAttemptEvent args)
    {
        args.Stopped = true;
        var wearer = args.Target;
        var shooter = args.Component.Shooter;
        _adminLogger.Add(LogType.BulletHit, LogImpact.Medium,
            $"{ToPrettyString(wearer)}'s armor {ToPrettyString(armor)} stopped {ToPrettyString(args.Projectile)} shot by {ToPrettyString(shooter)}");
        _stamina.TakeStaminaDamage(wearer, StaminaPerBulletStop, source: shooter, with: args.Projectile, visual: false, fixedAmount: true);
        _popup.PopupEntity(Loc.GetString("armor-bullet-stopped"), wearer, PopupType.Small);
        _audio.PlayPvs(BulletStopSound, wearer);
    }

    private void OnExaminedBallistic(Entity<StaminaBallisticArmorComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(StaminaBallisticArmorComponent)))
        {
            args.PushMarkup(Loc.GetString("armor-bullet-stop-examine",
                ("chance", MathF.Round(ent.Comp.StopChance * 100f)),
                ("stamina", StaminaPerBulletStop)));
        }
    }
}
