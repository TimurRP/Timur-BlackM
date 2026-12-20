using Content.Server._BlackM.StartingLoot;
using Content.Shared._BlackM.Elevator;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Radio.Components;
using Content.Shared.Roles.Jobs;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.Radio;

public sealed partial class DepartmentRadioStartingGearSystem : EntitySystem
{
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedStorageSystem _storage = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawnComplete);
        SubscribeLocalEvent<DepartmentRadioPendingGearComponent, StartingLootArrivalFinishedEvent>(OnArrivalFinished);
    }

    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent args)
    {
        if (args.JobId is not { } job ||
            !TryComp(args.Station, out MetaDataComponent? station) ||
            station.EntityPrototype?.ID != "BlackMesaStation" ||
            !HasComp<InventoryComponent>(args.Mob) ||
            StartingRadio(job) is not { } prototype)
            return;

        RemoveStartingHeadsets(args.Mob);
        GiveRadio(args.Mob, prototype);
    }

    private void RemoveStartingHeadsets(EntityUid mob)
    {
        var items = new Queue<EntityUid>();
        if (_inventory.TryGetSlots(mob, out var slots))
        {
            foreach (var slot in slots)
            {
                if (_inventory.TryGetSlotEntity(mob, slot.Name, out var equipped))
                    items.Enqueue(equipped.Value);
            }
        }

        foreach (var held in _hands.EnumerateHeld(mob))
            items.Enqueue(held);

        while (items.TryDequeue(out var item))
        {
            if (HasComp<HeadsetComponent>(item) && HasComp<ItemComponent>(item))
            {
                Del(item);
                continue;
            }

            if (TryComp<StorageComponent>(item, out var storage))
            {
                foreach (var content in storage.Container.ContainedEntities)
                    items.Enqueue(content);
            }
        }
    }

    private EntProtoId? StartingRadio(string job)
    {
        switch (job)
        {
            case "Captain": return "BlackMDepartmentRadioCaptain";
            case "HeadOfPersonnel": return "BlackMDepartmentRadioServiceHead";
            case "Quartermaster": return "BlackMDepartmentRadioCargoHead";
            case "HeadOfSecurity": return "BlackMDepartmentRadioSecurityHead";
            case "ResearchDirector": return "BlackMDepartmentRadioScienceHead";
            case "ChiefMedicalOfficer": return "BlackMDepartmentRadioMedicalHead";
            case "ChiefEngineer": return "BlackMDepartmentRadioEngineeringHead";
            case "IAA": return "BlackMDepartmentRadioCommand";
        }

        if (!_jobs.TryGetPrimaryDepartment(job, out var department))
            return "BlackMDepartmentRadioUnkeyed";

        return department.ID switch
        {
            "Service" => "BlackMDepartmentRadioService",
            "Cargo" => "BlackMDepartmentRadioCargo",
            "Security" => "BlackMDepartmentRadioSecurity",
            "Science" => "BlackMDepartmentRadioScience",
            "Medical" => "BlackMDepartmentRadioMedical",
            "Engineering" => "BlackMDepartmentRadioEngineering",
            "Silicon" or "CentralCommand" or "TaskForce" or "HECU" or "BlackOps" => null,
            _ => "BlackMDepartmentRadioUnkeyed",
        };
    }

    private void GiveRadio(EntityUid mob, EntProtoId prototype)
    {
        var radio = SpawnAtPosition(prototype, Transform(mob).Coordinates);
        if (_inventory.TryGetSlotEntity(mob, "back", out var backpack) &&
            TryComp<StorageComponent>(backpack, out var storage) &&
            _storage.Insert(backpack.Value, radio, out _, storageComp: storage, playSound: false))
            return;

        if (TryPutInPocket(mob, radio, "pocket1") || TryPutInPocket(mob, radio, "pocket2") ||
            _hands.TryPickupAnyHand(mob, radio, checkActionBlocker: false, animate: false))
            return;

        if (HasComp<BlackMArrivalDriveRiderComponent>(mob))
        {
            QueueDel(radio);
            EnsureComp<DepartmentRadioPendingGearComponent>(mob).Radio = prototype;
        }
    }

    private bool TryPutInPocket(EntityUid mob, EntityUid radio, string pocket)
    {
        return !_inventory.TryGetSlotEntity(mob, pocket, out _) &&
               _inventory.TryEquip(mob, radio, pocket, silent: true);
    }

    private void OnArrivalFinished(Entity<DepartmentRadioPendingGearComponent> ent, ref StartingLootArrivalFinishedEvent args)
    {
        var mob = ent.Owner;
        var radio = ent.Comp.Radio;
        RemComp<DepartmentRadioPendingGearComponent>(mob);
        Timer.Spawn(0, () =>
        {
            if (!TerminatingOrDeleted(mob))
                GiveRadio(mob, radio);
        });
    }
}

[RegisterComponent]
public sealed partial class DepartmentRadioPendingGearComponent : Component
{
    public EntProtoId Radio;
}
