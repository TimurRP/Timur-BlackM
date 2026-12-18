using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Movement.Systems;
using Content.Shared.Preferences;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Prototypes;

namespace Content.Server.Projectiles;

[RegisterComponent]
public sealed partial class BlackMCartridgeShotComponent : Component;

public sealed partial class ProjectileSystem
{
    [Dependency] private MovementModStatusSystem _blackMShotStatus = default!;

    private static readonly EntProtoId BlackMShotPain = "BlackMShotPainStatusEffect";

    private void InitializeBlackMShotPain()
    {
        SubscribeLocalEvent<CartridgeAmmoComponent, AmmoShotEvent>(OnBlackMCartridgeShot);
    }

    private void OnBlackMCartridgeShot(Entity<CartridgeAmmoComponent> ent, ref AmmoShotEvent args)
    {
        foreach (var projectile in args.FiredProjectiles)
        {
            if (!TerminatingOrDeleted(projectile) && HasComp<ProjectileComponent>(projectile))
                EnsureComp<BlackMCartridgeShotComponent>(projectile);
        }
    }

    private void ApplyBlackMShotPain(EntityUid projectile, EntityUid target, DamageSpecifier damage)
    {
        if (!HasComp<BlackMCartridgeShotComponent>(projectile) ||
            !damage.DamageDict.TryGetValue("Piercing", out var wound) || wound <= FixedPoint2.Zero ||
            !TryComp<HumanoidProfileComponent>(target, out var profile) ||
            profile.Species != HumanoidCharacterProfile.DefaultSpecies)
            return;

        _blackMShotStatus.TryUpdateMovementSpeedModDuration(target, BlackMShotPain, TimeSpan.FromSeconds(1.2), 0.4f, 0.3f);
    }
}
