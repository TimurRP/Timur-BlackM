using System.Linq;
using Content.Server.GameTicking;
using Content.Server.VendingMachines;
using Content.Shared._BlackM.Kovak;
using Content.Shared.Containers;
using Content.Shared.GameTicking.Events;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.VendingMachines.Components;
using Robust.Shared.Containers;

namespace Content.Server._BlackM.Kovak;

public sealed partial class KovakScenarioStockSystem : EntitySystem
{
    [Dependency] private KovakScenarioSystem _scenario = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private VendingMachineSystem _vending = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const string Drobe = "VendingMachineKovakDrobe";
    private const string Locker = "LockerSecurityFilled";

    private static readonly Dictionary<string, string> Alternatives = new()
    {
        ["ClothingUniformJumpsuitKovakSoldier"] = "ClothingUniformJumpsuitKovakSoldierSecurity",
        ["ClothingHeadHelmetKovakSoldier"] = "ClothingHeadHelmetKovakSoldierSecurity",
        ["ClothingOuterArmorKovakSoldier"] = "ClothingOuterArmorKovakSoldierSecurity",
        ["ClothingOuterArmorKovakChief"] = "ClothingOuterArmorKovakChiefSecurity",
    };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);
        SubscribeLocalEvent<MetaDataComponent, MapInitEvent>(OnMapInit,
            after: [typeof(VendingMachineSystem), typeof(ContainerFillSystem)]);
    }

    private void OnRoundStarting(RoundStartingEvent ev)
    {
        _scenario.ResolveBeforeStart();
        if (!_scenario.IsCanonicalRound)
            return;

        var targets = new List<EntityUid>();
        var query = AllEntityQuery<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out var xform))
        {
            if (xform.MapID != _ticker.DefaultMap || meta.EntityPrototype is not { } proto)
                continue;

            if (proto.ID is Drobe or Locker ||
                Alternatives.ContainsKey(proto.ID) &&
                (xform.ParentUid == xform.GridUid || xform.ParentUid == xform.MapUid))
                targets.Add(uid);
        }

        foreach (var uid in targets)
        {
            if (TerminatingOrDeleted(uid))
                continue;

            var meta = MetaData(uid);
            var id = meta.EntityPrototype?.ID;
            if (id == Drobe)
                PrepareDrobe(uid, meta.EntityLifeStage >= EntityLifeStage.MapInitialized);
            else if (id == Locker)
            {
                if (meta.EntityLifeStage >= EntityLifeStage.MapInitialized)
                    ReplaceLockerStock(uid);
            }
            else if (id != null && Alternatives.TryGetValue(id, out var alternative))
                ReplaceLoose(uid, alternative);
        }
    }

    private void OnMapInit(EntityUid uid, MetaDataComponent meta, MapInitEvent args)
    {
        if (!_scenario.IsCanonicalRound || TerminatingOrDeleted(uid))
            return;

        switch (meta.EntityPrototype?.ID)
        {
            case Drobe:
                PrepareDrobe(uid, true);
                break;
            case Locker:
                ReplaceLockerStock(uid);
                break;
        }
    }

    private void PrepareDrobe(EntityUid uid, bool alreadyStocked)
    {
        if (HasComp<KovakCanonicalDrobeComponent>(uid) ||
            !TryComp<VendingMachineComponent>(uid, out var machine))
            return;

        EnsureComp<KovakCanonicalDrobeComponent>(uid);
        machine.PackPrototypeId = KovakCanonicalDrobeSystem.Inventory;
        machine.Inventory.Clear();
        machine.EmaggedInventory.Clear();
        machine.ContrabandInventory.Clear();

        if (alreadyStocked)
            _vending.RestockInventoryFromPrototype(uid, machine, machine.InitialStockQuality);
        else
            Dirty(uid, machine);
    }

    private void ReplaceLockerStock(EntityUid uid)
    {
        if (!_containers.TryGetContainer(uid, SharedEntityStorageSystem.ContainerName, out var container))
            return;

        foreach (var item in container.ContainedEntities.ToArray())
        {
            if (TerminatingOrDeleted(item) ||
                MetaData(item).EntityPrototype is not { } proto ||
                !Alternatives.TryGetValue(proto.ID, out var alternative) ||
                !_containers.Remove(item, container, force: true))
                continue;

            if (TrySpawnInContainer(alternative, uid, container.ID, out _))
                Del(item);
            else
                _containers.Insert(item, container, force: true);
        }
    }

    private void ReplaceLoose(EntityUid uid, string alternative)
    {
        var xform = Transform(uid);
        if ((xform.ParentUid != xform.GridUid && xform.ParentUid != xform.MapUid) ||
            _containers.IsEntityInContainer(uid))
            return;

        var replacement = Spawn(alternative, xform.Coordinates);
        _transform.SetLocalRotation(replacement, xform.LocalRotation);
        Del(uid);
    }
}
