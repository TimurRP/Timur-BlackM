using Content.Shared._BlackM.CivilianClothing;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.Containers;

namespace Content.Shared.Station.Systems;

public sealed partial class StationSpawningSystem
{
    public void ApplyCivilianClothingIfApplicable(EntityUid wearer, HumanoidCharacterProfile? profile, JobPrototype? job)
    {
        if (job == null || job.JobEntity != null || profile?.CivilianClothing is not { } id || !ProtoMan.TryIndex(id, out var set))
            return;
        foreach (var department in ProtoMan.EnumeratePrototypes<DepartmentPrototype>())
        {
            if (!department.AllowsCivilianClothing && department.Roles.Contains(job.ID))
                return;
        }
        ApplyCivilianClothing(wearer, set, profile.CivilianClothingSeed, profile.Sex);
    }

    public void ApplyCivilianClothing(EntityUid wearer, CivilianClothingSetPrototype set, int seed, Sex sex)
    {
        if (!_inventory.TryGetSlots(wearer, out var slots))
            return;
        foreach (var slot in slots)
        {
            if (set.GetGearSeeded(slot.Name, seed, sex) is not { } chosen ||
                !ProtoMan.TryIndex(chosen, out var proto) || proto.Abstract)
                continue;
            var name = slot.Name;
            _inventory.TryGetSlotEntity(wearer, name, out var previous);
            if (previous is { } current && MetaData(current).EntityPrototype?.ID == chosen.Id)
                continue;
            var attachments = new List<(int Depth, string Slot, EntityUid Item)>();
            if (previous != null)
            {
                foreach (var dependent in slots)
                {
                    if (!_inventory.TryGetSlotEntity(wearer, dependent.Name, out var item))
                        continue;
                    var parent = dependent.DependsOn;
                    for (var depth = 1; parent != null && depth <= slots.Length; depth++)
                    {
                        if (parent == name)
                        {
                            attachments.Add((depth, dependent.Name, item.Value));
                            break;
                        }
                        parent = Array.Find(slots, s => s.Name == parent)?.DependsOn;
                    }
                }
                if (!_inventory.TryUnequip(wearer, name, out _, silent: true, force: true, reparent: false))
                    continue;
            }
            var replacement = Spawn(chosen, Transform(wearer).Coordinates);
            if (_inventory.TryEquip(wearer, replacement, name, silent: true, force: true))
            {
                if (previous is { } old && !ContainsCivilianGearItems(old))
                    Del(old);
            }
            else
            {
                Del(replacement);
                if (previous is { } old)
                    _inventory.TryEquip(wearer, old, name, silent: true, force: true);
            }
            attachments.Sort((a, b) => a.Depth.CompareTo(b.Depth));
            foreach (var (_, savedSlot, item) in attachments)
            {
                if (EntityManager.EntityExists(item) && !_inventory.TryGetSlotEntity(wearer, savedSlot, out _))
                    _inventory.TryEquip(wearer, item, savedSlot, silent: true, force: true);
            }
        }
    }

    private bool ContainsCivilianGearItems(EntityUid garment)
    {
        if (!TryComp<ContainerManagerComponent>(garment, out var manager))
            return false;
        foreach (var container in EntityManager.System<SharedContainerSystem>().GetAllContainers(garment, manager))
            if (container.Count != 0)
                return true;
        return false;
    }
}
