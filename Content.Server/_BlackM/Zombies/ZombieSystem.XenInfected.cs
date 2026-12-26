using System.Linq;
using Content.Server._BlackM.Zombies;
using Content.Shared._BlackM.Zombies;
using Content.Shared.Alert;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Prototypes;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Zombies;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

#pragma warning disable IDE0130
namespace Content.Server.Zombies;

public sealed partial class ZombieSystem
{
    [Dependency] private AlertsSystem _xenAlerts = default!;
    [Dependency] private MobThresholdSystem _xenThresholds = default!;

    private static readonly ProtoId<AlertPrototype> XenPendingInfectionAlert = "BlackMXenPendingInfection";

    private static readonly ProtoId<NpcFactionPrototype> XenFaction = "BlackMXen";
    private static readonly float[] XenBiteChances = [0.03f, 0.07f, 0.12f, 0.15f, 0.20f];
    private static readonly TimeSpan XenBiteResetDelay = TimeSpan.FromMinutes(1);

    private void InitializeXenInfection()
    {
        SubscribeLocalEvent<XenInfectedComponent, EntityZombifiedEvent>(OnMapXenZombified);
        SubscribeLocalEvent<XenBiteExposureComponent, EntityZombifiedEvent>(OnXenBiteZombified);
        SubscribeLocalEvent<PendingZombieComponent, ComponentShutdown>(OnXenInfectionCleared);
        SubscribeLocalEvent<ZombieComponent, ComponentShutdown>(OnXenZombieRemoved);
    }

    private void OnMapXenZombified(Entity<XenInfectedComponent> ent, ref EntityZombifiedEvent args)
    {
        if (ent.Comp.SpawnInfected)
            ConfigureXenZombie(ent);
    }

    private void OnXenBiteZombified(Entity<XenBiteExposureComponent> ent, ref EntityZombifiedEvent args)
    {
        if (!ent.Comp.Pending)
            return;

        ConfigureXenZombie(ent);
        if (TryComp<MobThresholdsComponent>(ent, out var thresholds))
        {
            if (_xenThresholds.TryGetThresholdForState(ent, MobState.Critical, out var crit, thresholds))
                _xenThresholds.SetMobStateThreshold(ent, crit.Value * 0.85f, MobState.Critical, thresholds);
            if (_xenThresholds.TryGetThresholdForState(ent, MobState.Dead, out var dead, thresholds))
                _xenThresholds.SetMobStateThreshold(ent, dead.Value * 0.85f, MobState.Dead, thresholds);
        }

        _xenAlerts.ClearAlert(ent.Owner, XenPendingInfectionAlert);
        RemCompDeferred<XenBiteExposureComponent>(ent);
    }

    private void ConfigureXenZombie(EntityUid uid)
    {
        if (!TryComp<ZombieComponent>(uid, out var zombie))
            return;

        EnsureComp<XenInfectedComponent>(uid);
        EnsureComp<XenInfectedVisualsComponent>(uid);
        EnsureComp<XenInfectedMovementComponent>(uid);
        if (zombie.BeforeZombifiedProfiles is { Count: > 0 } profiles)
        {
            _visualBody.ApplyProfiles(uid, profiles.ToDictionary(
                pair => pair.Key,
                pair => pair.Value with { EyeColor = zombie.EyeColor }));
            if (zombie.BeforeZombifiedMarkings is { } markings)
                _visualBody.ApplyMarkings(uid, markings);
        }

        zombie.EmoteSoundsId = "XenInfectedVoice";
        zombie.BiteSound = new SoundCollectionSpecifier("XenInfectedBites");
        if (TryComp<MeleeWeaponComponent>(uid, out var melee))
        {
            melee.HitSound = zombie.BiteSound;
            DirtyField(uid, melee, nameof(MeleeWeaponComponent.HitSound));
        }

        zombie.BaseZombieInfectionChance = XenBiteChances[0];
        zombie.MinZombieInfectionChance = 0f;
        _faction.ClearFactions(uid, dirty: false);
        _faction.AddFaction(uid, XenFaction);
    }

    private void OnXenZombieRemoved(Entity<ZombieComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        RemCompDeferred<XenInfectedVisualsComponent>(ent);
        RemCompDeferred<XenInfectedMovementComponent>(ent);
    }

    private void OnXenInfectionCleared(Entity<PendingZombieComponent> ent, ref ComponentShutdown args)
    {
        if (HasComp<ZombieComponent>(ent) || !TryComp<XenBiteExposureComponent>(ent, out var exposure) || !exposure.Pending)
            return;

        exposure.Pending = false;
        if (!TerminatingOrDeleted(ent))
            _xenAlerts.ClearAlert(ent.Owner, XenPendingInfectionAlert);
    }

    private void HandleXenBite(EntityUid target, ZombieComponent zombie, bool alive, MeleeHitEvent args)
    {
        TryComp<XenBiteExposureComponent>(target, out var exposure);
        var now = _timing.CurTime;
        var bites = exposure != null && now < exposure.ResetAt ? exposure.Bites : 0;
        var index = Math.Clamp(bites, 0, XenBiteChances.Length - 1);
        var chance = GetZombieInfectionChance(target, zombie, XenBiteChances[index]);
        if (chance <= 0f)
            return;

        exposure ??= EnsureComp<XenBiteExposureComponent>(target);
        exposure.Bites = Math.Min(index + 1, XenBiteChances.Length);
        exposure.ResetAt = now + XenBiteResetDelay;

        if (alive && !_random.Prob(chance))
            return;

        exposure.Pending = true;
        if (!alive)
        {
            ZombifyEntity(target);
            args.Handled = true;
            return;
        }

        EnsureComp<PendingZombieComponent>(target);
        EnsureComp<ZombifyOnDeathComponent>(target);
        _xenAlerts.ShowAlert(target, XenPendingInfectionAlert);
    }
}
