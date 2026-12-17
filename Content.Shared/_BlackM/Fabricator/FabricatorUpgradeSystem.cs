using Content.Shared._BlackM.Armor;
using Content.Shared.Armor;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._BlackM.Fabricator;

public sealed partial class BlackMFabricatorUpgradeSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedGunSystem _guns = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public const string ContainerId = "upgrades";
    private static readonly ProtoId<DamageTypePrototype> Piercing = "Piercing";
    private static readonly SoundPathSpecifier InstallSound = new("/Audio/_BlackM/Fabricator/install.ogg");
    private static readonly AudioParams InstallAudio = AudioParams.Default.WithMaxDistance(5f).WithReferenceDistance(1.5f);
    private const float PiercingBonus = 0.10f;
    private const float RicochetBonus = 0.10f;
    private const float StabilizedSpread = 0.70f;
    private const float AutoFireRate = 6f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BlackMFabricatorUpgradeComponent, BeforeRangedInteractEvent>(OnInstall);
        SubscribeLocalEvent<BlackMInstalledUpgradesComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<BlackMInstalledUpgradesComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<BlackMInstalledUpgradesComponent, GunRefreshModifiersEvent>(OnRefresh, after: [typeof(SharedWieldableSystem)]);
        SubscribeLocalEvent<BlackMInstalledUpgradesComponent, InventoryRelayedEvent<DamageModifyEvent>>(OnDamage);
        SubscribeLocalEvent<BlackMInstalledUpgradesComponent, InventoryRelayedEvent<CoefficientQueryEvent>>(OnQuery);
        SubscribeLocalEvent<BlackMInstalledUpgradesComponent, ArmorExamineEvent>(OnArmorExamined);
    }

    private void OnInstall(Entity<BlackMFabricatorUpgradeComponent> module, ref BeforeRangedInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target ||
            !HasComp<GunComponent>(target) && !HasComp<ArmorComponent>(target))
            return;

        args.Handled = true;
        if (_net.IsClient)
            return;

        var recipe = ProtoMan.Index(module.Comp.Recipe);
        var kind = module.Comp.Kind;
        if (MetaData(target).EntityPrototype is not { } prototype ||
            !recipe.Compatible.Contains(new EntProtoId(prototype.ID)) ||
            MetaData(module).EntityPrototype?.ID != recipe.Output.Id ||
            !(kind == BlackMUpgradeKind.Kevlar ? HasComp<ArmorComponent>(target) : HasComp<GunComponent>(target)))
        {
            _popup.PopupEntity(Loc.GetString("blackm-fab-upgrade-wrong"), target, args.User);
            return;
        }

        if (TryComp<BlackMInstalledUpgradesComponent>(target, out var upgrades) &&
            (upgrades.Installed & kind) != 0)
        {
            _popup.PopupEntity(Loc.GetString("blackm-fab-upgrade-already"), target, args.User);
            return;
        }

        var container = _containers.EnsureContainer<Container>(target, ContainerId);
        if (!_containers.Insert(module.Owner, container))
            return;

        upgrades ??= EnsureComp<BlackMInstalledUpgradesComponent>(target);
        SetInstalled((target, upgrades), kind, true);
        _audio.PlayPvs(InstallSound, target, InstallAudio);
        _popup.PopupEntity(Loc.GetString("blackm-fab-upgrade-success", ("module", module.Owner)), target, args.User);
    }

    private void OnRemoved(Entity<BlackMInstalledUpgradesComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (_net.IsClient || args.Container.ID != ContainerId || TerminatingOrDeleted(ent) ||
            !TryComp<BlackMFabricatorUpgradeComponent>(args.Entity, out var module))
            return;

        SetInstalled(ent, module.Kind, false);
    }

    private void SetInstalled(Entity<BlackMInstalledUpgradesComponent> ent, BlackMUpgradeKind kind, bool installed)
    {
        if (installed)
            ent.Comp.Installed |= kind;
        else
            ent.Comp.Installed &= ~kind;
        Dirty(ent);

        if (kind == BlackMUpgradeKind.Kevlar)
        {
            SetKevlar(ent, installed);
            return;
        }

        if (!TryComp<GunComponent>(ent, out var gun))
            return;

        if (kind == BlackMUpgradeKind.AutoLoader)
            _guns.SetBlackMAutoLoader((ent.Owner, gun), installed);

        _guns.RefreshModifiers((ent.Owner, gun));
    }

    private void SetKevlar(Entity<BlackMInstalledUpgradesComponent> ent, bool installed)
    {
        if (TryComp<StaminaBallisticArmorComponent>(ent, out var ballistic))
        {
            if (installed)
            {
                ent.Comp.OriginalBallisticStopChance ??= ballistic.StopChance;
                ballistic.StopChance = Math.Clamp(ent.Comp.OriginalBallisticStopChance.Value + RicochetBonus, 0f, 1f);
            }
            else if (ent.Comp.OriginalBallisticStopChance is { } original)
            {
                ballistic.StopChance = original;
                ent.Comp.OriginalBallisticStopChance = null;
            }

            Dirty(ent.Owner, ballistic);
            return;
        }

        if (!installed)
        {
            if (ent.Comp.OriginalMinRicochet is { } min && ent.Comp.OriginalMaxRicochet is { } max)
            {
                var restored = EnsureComp<StaminaRicochetArmorComponent>(ent);
                restored.MinRicochetChance = min;
                restored.MaxRicochetChance = max;
                Dirty(ent.Owner, restored);
            }
            else
                RemCompDeferred<StaminaRicochetArmorComponent>(ent.Owner);
            return;
        }

        TryComp<StaminaRicochetArmorComponent>(ent, out var ricochet);
        ent.Comp.OriginalMinRicochet = ricochet?.MinRicochetChance;
        ent.Comp.OriginalMaxRicochet = ricochet?.MaxRicochetChance;
        ricochet ??= EnsureComp<StaminaRicochetArmorComponent>(ent);
        ricochet.MinRicochetChance = MathF.Min(1f, (ent.Comp.OriginalMinRicochet ?? 0f) + RicochetBonus);
        ricochet.MaxRicochetChance = MathF.Min(1f, (ent.Comp.OriginalMaxRicochet ?? 0f) + RicochetBonus);
        Dirty(ent.Owner, ricochet);
    }

    private void OnRefresh(Entity<BlackMInstalledUpgradesComponent> ent, ref GunRefreshModifiersEvent args)
    {
        if ((ent.Comp.Installed & BlackMUpgradeKind.AutoLoader) != 0)
            args.FireRate = AutoFireRate;

        if ((ent.Comp.Installed & BlackMUpgradeKind.Stabilizer) == 0)
            return;

        if (args.MinAngle.Theta < 0 || args.MaxAngle.Theta < args.MinAngle.Theta)
        {
            args.MinAngle = args.Gun.Comp.MinAngle;
            args.MaxAngle = args.Gun.Comp.MaxAngle;
        }

        args.MinAngle *= StabilizedSpread;
        args.MaxAngle *= StabilizedSpread;
        args.AngleIncrease *= StabilizedSpread;
    }

    private float PiercingFactor(Entity<BlackMInstalledUpgradesComponent> ent)
    {
        if ((ent.Comp.Installed & BlackMUpgradeKind.Kevlar) == 0 ||
            !TryComp<ArmorComponent>(ent, out var armor))
            return 1f;

        var coefficient = armor.Modifiers.Coefficients.GetValueOrDefault(Piercing, 1f);
        return coefficient > 0f ? MathF.Max(0f, coefficient - PiercingBonus) / coefficient : 1f;
    }

    private void OnDamage(Entity<BlackMInstalledUpgradesComponent> ent, ref InventoryRelayedEvent<DamageModifyEvent> args)
    {
        var factor = PiercingFactor(ent);
        if (factor != 1f)
            args.Args.Damage = DamageSpecifier.ApplyModifierSet(args.Args.Damage,
                new DamageModifierSet { Coefficients = { [Piercing] = factor } });
    }

    private void OnQuery(Entity<BlackMInstalledUpgradesComponent> ent, ref InventoryRelayedEvent<CoefficientQueryEvent> args)
    {
        var factor = PiercingFactor(ent);
        if (factor == 1f)
            return;

        var coefficients = args.Args.DamageModifiers.Coefficients;
        coefficients[Piercing] = coefficients.GetValueOrDefault(Piercing, 1f) * factor;
    }

    private void OnArmorExamined(Entity<BlackMInstalledUpgradesComponent> ent, ref ArmorExamineEvent args)
    {
        if ((ent.Comp.Installed & BlackMUpgradeKind.Kevlar) == 0)
            return;

        args.Msg.PushNewline();
        var protection = HasComp<StaminaBallisticArmorComponent>(ent)
            ? "blackm-fab-upgrade-armor-stop"
            : "blackm-fab-upgrade-armor";
        args.Msg.AddText(Loc.GetString(protection));
    }

    private void OnExamined(Entity<BlackMInstalledUpgradesComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !_containers.TryGetContainer(ent, ContainerId, out var container))
            return;

        foreach (var module in container.ContainedEntities)
            args.PushText(Loc.GetString("blackm-fab-upgrade-installed", ("module", module)));
    }
}
