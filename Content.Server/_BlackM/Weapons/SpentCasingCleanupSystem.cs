using Content.Shared._BlackM.CCVar;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.Weapons;

[RegisterComponent, AutoGenerateComponentPause, UnsavedComponent]
public sealed partial class SpentCasingCleanupComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ExpiresAt;
}

public sealed partial class SpentCasingCleanupSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);
    private readonly HashSet<EntityUid> _changed = new();
    private readonly List<EntityUid> _expired = new();
    private bool _enabled;
    private bool _rescan;
    private TimeSpan _nextExpiryCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CartridgeAmmoComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<CartridgeAmmoComponent, EntParentChangedMessage>(OnParentChanged);
        SubscribeLocalEvent<CartridgeAmmoComponent, EntGotInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<CartridgeAmmoComponent, EntGotRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<CartridgeAmmoComponent, EntityUnpausedEvent>(OnUnpaused);
        _cfg.OnValueChanged(BlackMCVars.SpentCasingCleanupEnabled, OnEnabledChanged, true);
    }

    public override void Shutdown()
    {
        _cfg.UnsubValueChanged(BlackMCVars.SpentCasingCleanupEnabled, OnEnabledChanged);
        _changed.Clear();
        _expired.Clear();
        base.Shutdown();
    }

    private void OnEnabledChanged(bool enabled)
    {
        if (_enabled == enabled)
            return;

        _enabled = enabled;
        _rescan = enabled;
        _changed.Clear();

        if (enabled)
            return;

        var scheduled = new List<EntityUid>();
        var query = AllEntityQuery<SpentCasingCleanupComponent>();
        while (query.MoveNext(out var uid, out _))
            scheduled.Add(uid);

        foreach (var uid in scheduled)
        {
            if (!TerminatingOrDeleted(uid))
                RemComp<SpentCasingCleanupComponent>(uid);
        }
    }

    private void QueueChange(EntityUid uid)
    {
        if (_enabled)
            _changed.Add(uid);
    }

    private void OnMapInit(EntityUid uid, CartridgeAmmoComponent comp, MapInitEvent args) => QueueChange(uid);

    private void OnParentChanged(Entity<CartridgeAmmoComponent> ent, ref EntParentChangedMessage args) =>
        QueueChange(ent.Owner);

    private void OnInserted(EntityUid uid, CartridgeAmmoComponent comp, EntGotInsertedIntoContainerMessage args)
    {
        if (_enabled)
            RemComp<SpentCasingCleanupComponent>(uid);
    }

    private void OnRemoved(EntityUid uid, CartridgeAmmoComponent comp, EntGotRemovedFromContainerMessage args) =>
        QueueChange(uid);

    private void OnUnpaused(EntityUid uid, CartridgeAmmoComponent comp, ref EntityUnpausedEvent args) =>
        QueueChange(uid);

    private bool ShouldClean(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid) ||
            !TryComp<CartridgeAmmoComponent>(uid, out var ammo) ||
            !ammo.Spent || !ammo.MarkSpentAsTrash || ammo.DeleteOnSpawn)
            return false;

        var xform = Transform(uid);
        if (xform.Anchored || xform.MapUid == null ||
            xform.ParentUid != xform.GridUid && xform.ParentUid != xform.MapUid ||
            _containers.IsEntityInContainer(uid))
            return false;

        return MetaData(uid).EntityPrototype?.ID is
            "CartridgePistol" or "CartridgePistolPractice" or
            "CartridgeMagnum" or "CartridgeMagnumPractice" or
            "CartridgeLightRifle" or "CartridgeLightRiflePractice" or
            "CartridgeRifle" or "CartridgeRiflePractice" or
            "ShellShotgun" or "ShellShotgunSlug" or "ShellShotgunPractice";
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_enabled)
            return;

        var now = _timing.CurTime;
        if (_rescan)
        {
            _rescan = false;
            var cartridges = EntityQueryEnumerator<CartridgeAmmoComponent>();
            while (cartridges.MoveNext(out var uid, out var cartridge))
            {
                if (cartridge.Spent && ShouldClean(uid))
                    _changed.Add(uid);
            }
        }

        foreach (var uid in _changed)
        {
            if (TerminatingOrDeleted(uid))
                continue;

            if (!ShouldClean(uid))
            {
                RemComp<SpentCasingCleanupComponent>(uid);
                continue;
            }

            if (!MetaData(uid).EntityPaused && !HasComp<SpentCasingCleanupComponent>(uid))
                EnsureComp<SpentCasingCleanupComponent>(uid).ExpiresAt = now + Lifetime;
        }

        _changed.Clear();
        if (now < _nextExpiryCheck)
            return;

        _nextExpiryCheck = now + TimeSpan.FromSeconds(1);
        var query = EntityQueryEnumerator<SpentCasingCleanupComponent>();
        while (query.MoveNext(out var uid, out var casing))
        {
            if (now >= casing.ExpiresAt)
                _expired.Add(uid);
        }

        foreach (var uid in _expired)
        {
            if (!_enabled)
                break;

            if (TerminatingOrDeleted(uid))
                continue;

            if (ShouldClean(uid))
                Del(uid);
            else
                RemComp<SpentCasingCleanupComponent>(uid);
        }

        _expired.Clear();
    }
}
