using Content.Server.Administration.Logs;
using Content.Server.Destructible;
using Content.Server.Effects;
using Content.Server.Weapons.Ranged.Systems;
// BlackM
using Content.Shared._BlackM.Fabricator;
using Content.Shared.Armor;
using Content.Shared.Camera;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
// BlackM
using Content.Shared.Inventory;
using Content.Shared.Projectiles;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;

namespace Content.Server.Projectiles;

public sealed partial class ProjectileSystem : SharedProjectileSystem
{
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private ColorFlashEffectSystem _color = default!;
    [Dependency] private DamageableSystem _damageableSystem = default!;
    [Dependency] private DestructibleSystem _destructibleSystem = default!;
    [Dependency] private GunSystem _guns = default!;
    // BlackM
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedCameraRecoilSystem _sharedCameraRecoil = default!;

    // BlackM
    private const float VestPenetrationStaminaReduction = 10f;
    private const float KevlarPenetrationStaminaReduction = 5f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ProjectileComponent, StartCollideEvent>(OnStartCollide);
        InitializeBlackMShotPain(); // BlackM
    }

    private void OnStartCollide(EntityUid uid, ProjectileComponent component, ref StartCollideEvent args)
    {
        // This is so entities that shouldn't get a collision are ignored.
        if (args.OurFixtureId != ProjectileFixture || !args.OtherFixture.Hard
            || component.ProjectileSpent || component is { Weapon: null, OnlyCollideWhenShot: true })
            return;

        var target = args.OtherEntity;
        // it's here so this check is only done once before possible hit
        var attemptEv = new ProjectileReflectAttemptEvent(uid, component, false);
        RaiseLocalEvent(target, ref attemptEv);
        if (attemptEv.Cancelled)
        {
            SetShooter(uid, component, target);
            return;
        }

        // BlackM
        if (component.StoppableByBallisticArmor)
        {
            var stop = new BulletStopAttemptEvent(target, uid, component);
            RaiseLocalEvent(target, ref stop);
            if (stop.Stopped)
            {
                component.ProjectileSpent = true;
                component.StoppedByBallisticArmor = true;
                QueueDel(uid);
                return;
            }
        }

        var damageEv = new BeforeProjectileHitEvent(component.Damage, target, component.Shooter);
        RaiseLocalEvent(uid, ref damageEv);
        // BlackM
        var projectileDamage = damageEv.Damage * _damageableSystem.UniversalProjectileDamageModifier;
        var staminaReduction = component.StoppableByBallisticArmor &&
                               HasComp<StaminaDamageOnCollideComponent>(uid) && HasPiercingDamage(projectileDamage)
            ? GetVestPenetrationStaminaReduction(target)
            : 0f;
        var ev = new ProjectileHitEvent(projectileDamage, target, component.Shooter, DeferStaminaDamage: staminaReduction > 0f);
        RaiseLocalEvent(uid, ref ev);

        var otherName = ToPrettyString(target);
        var damageRequired = _destructibleSystem.DestroyedAt(target);
        if (TryComp<DamageableComponent>(target, out var damageableComponent))
        {
            damageRequired -= _damageableSystem.GetTotalDamage((target, damageableComponent));
            damageRequired = FixedPoint2.Max(damageRequired, FixedPoint2.Zero);
        }

        if (_damageableSystem.TryChangeDamage((target, damageableComponent), ev.Damage, out var damage, component.IgnoreResistances, origin: component.Shooter))
        {
            if (!Deleted(target))
            {
                ApplyBlackMShotPain(uid, target, damage); // BlackM
                _color.RaiseEffect(Color.Red, new List<EntityUid> { target }, Filter.Pvs(target, entityManager: EntityManager));
            }

            var shotByString = Exists(component.Shooter)
                ? $"{ToPrettyString(component.Shooter!.Value):user}"
                : "a now deleted entity (grenade?)";

            _adminLogger.Add(LogType.BulletHit,
                LogImpact.Medium,
                $"Projectile {ToPrettyString(uid):projectile} shot by {shotByString} hit {otherName:target} and dealt {damage:damage} damage");


            component.ProjectileSpent = !TryPenetrate((uid, component), damage, damageRequired);
        }
        else
        {
            component.ProjectileSpent = true;
        }

        // BlackM
        if (staminaReduction > 0f && !Deleted(target))
        {
            var reduction = HasPiercingDamage(damage) ? staminaReduction : 0f;
            var staminaHit = new ProjectileStaminaHitEvent(target, reduction);
            RaiseLocalEvent(uid, ref staminaHit);
        }

        if (!Deleted(target))
        {
            _guns.PlayImpactSound(target, damage, component.SoundHit, component.ForceSound);

            if (!args.OurBody.LinearVelocity.IsLengthZero())
                _sharedCameraRecoil.KickCamera(target, args.OurBody.LinearVelocity.Normalized());
        }

        if (component.DeleteOnCollide && component.ProjectileSpent)
            QueueDel(uid);

        if (component.ImpactEffect != null && TryComp(uid, out TransformComponent? xform))
        {
            RaiseNetworkEvent(new ImpactEffectEvent(component.ImpactEffect, GetNetCoordinates(xform.Coordinates)), Filter.Pvs(xform.Coordinates, entityMan: EntityManager));
        }
    }

    // BlackM
    private static bool HasPiercingDamage(DamageSpecifier damage) =>
        damage.DamageDict.TryGetValue("Piercing", out var piercing) && piercing > FixedPoint2.Zero;

    private float GetVestPenetrationStaminaReduction(EntityUid target)
    {
        if (!_inventory.TryGetSlotEntity(target, "outerClothing", out var vest) || !HasComp<ArmorComponent>(vest.Value))
            return 0f;

        var hasKevlar = TryComp<BlackMInstalledUpgradesComponent>(vest.Value, out var upgrades) &&
                        (upgrades.Installed & BlackMUpgradeKind.Kevlar) != 0;
        return VestPenetrationStaminaReduction + (hasKevlar ? KevlarPenetrationStaminaReduction : 0f);
    }

    private bool TryPenetrate(Entity<ProjectileComponent> projectile, DamageSpecifier damage, FixedPoint2 damageRequired)
    {
        // If penetration is to be considered, we need to do some checks to see if the projectile should stop.
        if (projectile.Comp.PenetrationThreshold == 0)
            return false;

        // If a damage type is required, stop the bullet if the hit entity doesn't have that type.
        if (projectile.Comp.PenetrationDamageTypeRequirement != null)
        {
            foreach (var requiredDamageType in projectile.Comp.PenetrationDamageTypeRequirement)
            {
                if (damage.DamageDict.Keys.Contains(requiredDamageType))
                    continue;

                return false;
            }
        }

        // If the object won't be destroyed, it "tanks" the penetration hit.
        if (damage.GetTotal() < damageRequired)
        {
            return false;
        }

        if (!projectile.Comp.ProjectileSpent)
        {
            projectile.Comp.PenetrationAmount += damageRequired;
            // The projectile has dealt enough damage to be spent.
            if (projectile.Comp.PenetrationAmount >= projectile.Comp.PenetrationThreshold)
            {
                return false;
            }
        }

        return true;
    }
}
