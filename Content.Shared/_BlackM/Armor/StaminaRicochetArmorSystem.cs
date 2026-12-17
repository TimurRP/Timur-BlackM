using Content.Shared.Administration.Logs;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Random;

namespace Content.Shared._BlackM.Armor;

public sealed partial class StaminaRicochetArmorSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ISharedAdminLogManager _adminLogger = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedStaminaSystem _stamina = default!;

    public override void Initialize()
    {
        base.Initialize();

        Subs.SubscribeWithRelay<StaminaRicochetArmorComponent, ProjectileReflectAttemptEvent>(OnProjectileReflectAttempt, held: false);
        Subs.SubscribeWithRelay<StaminaRicochetArmorComponent, HitScanReflectAttemptEvent>(OnHitscanReflectAttempt, held: false);
        SubscribeLocalEvent<StaminaRicochetArmorComponent, ExaminedEvent>(OnExamined);
        InitializeBallistic();
    }


    public float GetRicochetChance(StaminaRicochetArmorComponent comp, EntityUid? wearer)
    {
        var staminaFraction = 1f;

        if (wearer != null && TryComp<StaminaComponent>(wearer.Value, out var stamina))
        {
            if (stamina.Critical && comp.CritAlwaysPenetrates)
                return 0f;

            if (stamina.CritThreshold > 0f)
            {
                var damage = _stamina.GetStaminaDamage(wearer.Value, stamina);
                staminaFraction = 1f - Math.Clamp(damage / stamina.CritThreshold, 0f, 1f);
            }
        }

        var curve = MathF.Pow(staminaFraction, MathF.Max(comp.StaminaExponent, 0.01f));
        var chance = comp.MinRicochetChance + (comp.MaxRicochetChance - comp.MinRicochetChance) * curve;
        return Math.Clamp(chance, 0f, 1f);
    }

    private bool TryGetWearer(Entity<StaminaRicochetArmorComponent> armor, out EntityUid wearer)
    {
        if (armor.Comp.Innate)
        {
            wearer = armor.Owner;
            return true;
        }

        wearer = default;

        if (!_inventory.TryGetContainingSlot(armor.Owner, out var slot)
            || (slot.SlotFlags & armor.Comp.SlotFlags) == 0)
            return false;

        wearer = Transform(armor).ParentUid;
        return wearer.IsValid();
    }



    private void OnProjectileReflectAttempt(Entity<StaminaRicochetArmorComponent> ent, ref ProjectileReflectAttemptEvent args)
    {
        if (args.Cancelled || args.Component.StoppableByBallisticArmor || HasComp<StaminaBallisticArmorComponent>(ent))
            return;

        if (!TryGetWearer(ent, out var wearer))
            return;

        var projectile = args.ProjUid;
        if (!TryComp<ReflectiveComponent>(projectile, out var reflective)
            || (ent.Comp.Reflects & reflective.Reflective) == 0x0
            || !TryComp<PhysicsComponent>(projectile, out var physics))
            return;

        var shooter = args.Component.Shooter;
        if (!_random.Prob(GetRicochetChance(ent.Comp, wearer)))
        {
            OnPenetrated(ent.Comp, wearer);
            return;
        }

        var rotation = _random.NextAngle(-ent.Comp.Spread / 2, ent.Comp.Spread / 2).Opposite();
        var existingVelocity = _physics.GetMapLinearVelocity(projectile, component: physics);
        var relativeVelocity = existingVelocity - _physics.GetMapLinearVelocity(wearer);
        var newVelocity = rotation.RotateVec(relativeVelocity);
        var difference = newVelocity - existingVelocity;

        _physics.SetLinearVelocity(projectile, physics.LinearVelocity + difference, body: physics);

        var locRot = Transform(projectile).LocalRotation;
        var newRot = rotation.RotateVec(locRot.ToVec());
        _transform.SetLocalRotation(projectile, newRot.ToAngle());

        _adminLogger.Add(LogType.BulletHit, LogImpact.Medium,
            $"{ToPrettyString(wearer)}'s armor {ToPrettyString(ent.Owner)} ricocheted {ToPrettyString(projectile)} shot by {ToPrettyString(shooter)}");

        args.Component.Shooter = wearer;
        args.Component.Weapon = wearer;
        Dirty(projectile, args.Component);

        OnRicochet(ent.Comp, wearer, shooter, projectile);
        args.Cancelled = true;
    }



    private void OnHitscanReflectAttempt(Entity<StaminaRicochetArmorComponent> ent, ref HitScanReflectAttemptEvent args)
    {
        if (args.Reflected || HasComp<StaminaBallisticArmorComponent>(ent))
            return;

        if ((ent.Comp.Reflects & args.Reflective) == 0x0)
            return;

        if (!TryGetWearer(ent, out var wearer))
            return;

        if (!_random.Prob(GetRicochetChance(ent.Comp, wearer)))
        {
            OnPenetrated(ent.Comp, wearer);
            return;
        }

        var spread = _random.NextAngle(-ent.Comp.Spread / 2, ent.Comp.Spread / 2);
        args.Direction = -spread.RotateVec(args.Direction);
        args.Reflected = true;

        _adminLogger.Add(LogType.HitScanHit, LogImpact.Medium,
            $"{ToPrettyString(wearer)}'s armor {ToPrettyString(ent.Owner)} ricocheted hitscan from {ToPrettyString(args.SourceItem)} shot by {ToPrettyString(args.Shooter)}");

        OnRicochet(ent.Comp, wearer, args.Shooter, args.SourceItem);
    }



    private void OnRicochet(StaminaRicochetArmorComponent comp, EntityUid wearer, EntityUid? shooter, EntityUid? with)
    {
        if (comp.StaminaDamagePerRicochet > 0f)
        {
            _stamina.TakeStaminaDamage(wearer, comp.StaminaDamagePerRicochet,
                source: shooter, with: with, ignoreResist: !comp.ApplyStaminaResistance);
        }

        if (!_net.IsServer)
            return;

        _popup.PopupEntity(Loc.GetString(comp.RicochetPopup), wearer, PopupType.Small);
        _audio.PlayPvs(comp.SoundOnRicochet, wearer);
    }

    private void OnPenetrated(StaminaRicochetArmorComponent comp, EntityUid wearer)
    {
        if (!_net.IsServer)
            return;

        _popup.PopupEntity(Loc.GetString(comp.PenetratePopup), wearer, PopupType.SmallCaution);
        _audio.PlayPvs(comp.SoundOnPenetrate, wearer);
    }



    private void OnExamined(Entity<StaminaRicochetArmorComponent> ent, ref ExaminedEvent args)
    {
        if (!ent.Comp.Examinable || HasComp<StaminaBallisticArmorComponent>(ent))
            return;

        using (args.PushGroup(nameof(StaminaRicochetArmorComponent)))
        {
            args.PushMarkup(Loc.GetString("blackops-armor-ricochet-examine",
                ("max", MathF.Round(ent.Comp.MaxRicochetChance * 100f)),
                ("min", MathF.Round(ent.Comp.MinRicochetChance * 100f))));

            if (args.IsInDetailsRange && TryGetWearer(ent, out var wearer))
            {
                args.PushMarkup(Loc.GetString("blackops-armor-ricochet-examine-current",
                    ("chance", MathF.Round(GetRicochetChance(ent.Comp, wearer) * 100f))));
            }
        }
    }

}
