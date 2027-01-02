using System.Linq;
using Content.Client._BlackM.Body;
using Content.Client.Body;
using Content.Client.DisplacementMap;
using Content.Client.Inventory;
using Content.Shared._BlackM.Belly;
using Content.Shared.Body;
using Content.Shared.Clothing;
using Content.Shared.DisplacementMap;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.Belly;

public sealed partial class BellyVisualsSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MarkingManager _marking = default!;
    [Dependency] private DisplacementMapSystem _displacement = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const string JumpsuitSlot = "jumpsuit";
    private const string DisplacementSuffix = "-displacement";
    private const int MapSize = 32;

    private static readonly string[] ClothingSlots = { JumpsuitSlot, "outerClothing", "belt" };

    private static readonly HumanoidVisualLayers[] MarkingLayers =
    {
        HumanoidVisualLayers.Chest,
        HumanoidVisualLayers.UndergarmentTop,
        HumanoidVisualLayers.UndergarmentBottom,
    };

    private readonly Dictionary<string, BellySizePrototype> _byMarking = new();
    private readonly HashSet<string> _states = new();

    private EntityQuery<SpriteComponent> _spriteQuery;
    private EntityQuery<VisualOrganMarkingsComponent> _markingsQuery;
    private EntityQuery<VisualOrganComponent> _visualOrganQuery;
    private EntityQuery<StaticBodyVisualsComponent> _staticQuery;
    private EntityQuery<BellyVisualsComponent> _bellyQuery;
    private EntityQuery<InventoryComponent> _inventoryQuery;
    private EntityQuery<InventorySlotsComponent> _slotsQuery;
    private EntityQuery<HumanoidProfileComponent> _profileQuery;

    public override void Initialize()
    {
        base.Initialize();

        _spriteQuery = GetEntityQuery<SpriteComponent>();
        _markingsQuery = GetEntityQuery<VisualOrganMarkingsComponent>();
        _visualOrganQuery = GetEntityQuery<VisualOrganComponent>();
        _staticQuery = GetEntityQuery<StaticBodyVisualsComponent>();
        _bellyQuery = GetEntityQuery<BellyVisualsComponent>();
        _inventoryQuery = GetEntityQuery<InventoryComponent>();
        _slotsQuery = GetEntityQuery<InventorySlotsComponent>();
        _profileQuery = GetEntityQuery<HumanoidProfileComponent>();

        SubscribeLocalEvent<BodyVisualsUpdatedEvent>(OnBodyVisualsUpdated);
        SubscribeLocalEvent<EquipmentVisualsUpdatedEvent>(OnEquipmentVisualsUpdated);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);

        CacheSizes();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<BellySizePrototype>() && !args.WasModified<DisplacementDataPrototype>())
            return;

        var applied = EntityQueryEnumerator<BellyVisualsComponent, SpriteComponent>();
        while (applied.MoveNext(out var uid, out var belly, out var sprite))
        {
            Clear((uid, sprite), belly);
        }

        CacheSizes();

        var query = EntityQueryEnumerator<VisualOrganMarkingsComponent, OrganComponent>();
        while (query.MoveNext(out var uid, out var markings, out var organ))
        {
            if (organ.Body is { } body)
                Refresh(body, (uid, markings));
        }
    }

    private void CacheSizes()
    {
        _byMarking.Clear();
        _states.Clear();

        foreach (var size in _proto.EnumeratePrototypes<BellySizePrototype>())
        {
            _byMarking[size.Marking.Id] = size;
            AddState(size.Displacement);

            if (size.FemaleJumpsuitDisplacement is { } female)
                AddState(female);
        }
    }

    private void AddState(ProtoId<DisplacementDataPrototype> id)
    {
        if (_proto.TryIndex(id, out var proto) && GetState(proto.Displacement) is { } state)
            _states.Add(state);
    }

    private static string? GetState(DisplacementData data)
    {
        return data.SizeMaps.TryGetValue(MapSize, out var layer) ? layer.State : null;
    }

    private void OnBodyVisualsUpdated(BodyVisualsUpdatedEvent args)
    {
        if (!_markingsQuery.TryComp(args.Organ, out var markings))
            return;

        if (!args.Removed)
        {
            Refresh(args.Body, (args.Organ, markings));
            return;
        }

        if (!_bellyQuery.TryComp(args.Body, out var belly)
            || belly.Organ != args.Organ
            || !_spriteQuery.TryComp(args.Body, out var sprite))
            return;

        Clear((args.Body, sprite), belly);
        RemComp(args.Body, belly);
    }

    private void Refresh(EntityUid body, Entity<VisualOrganMarkingsComponent> organ)
    {
        var data = organ.Comp.MarkingData;
        if (!data.Layers.Contains(HumanoidVisualLayers.Overlay))
            return;

        UpdateBody(body, organ, GetSize(organ, organ.Comp, body));
    }

    private BellySizePrototype? GetSize(EntityUid organ, VisualOrganMarkingsComponent markings, EntityUid body)
    {
        if (_staticQuery.HasComp(body))
            return null;

        if (_visualOrganQuery.TryComp(organ, out var visual) && visual.Displacement != null)
            return null;

        var all = markings.Markings;
        if (!all.TryGetValue(HumanoidVisualLayers.Overlay, out var list))
            return null;

        foreach (var marking in list)
        {
            if (_byMarking.TryGetValue(marking.MarkingId.Id, out var size))
                return size;
        }

        return null;
    }

    private void UpdateBody(EntityUid body, Entity<VisualOrganMarkingsComponent> organ, BellySizePrototype? size)
    {
        if (!_spriteQuery.TryComp(body, out var sprite))
            return;

        _bellyQuery.TryComp(body, out var belly);

        if (size == null || !_proto.TryIndex(size.Displacement, out var displacement))
        {
            if (belly == null)
                return;

            Clear((body, sprite), belly);
            RemComp(body, belly);
            return;
        }

        belly ??= AddComp<BellyVisualsComponent>(body);
        belly.Organ = organ;

        if (belly.Size?.Id != size.ID)
        {
            belly.Size = size.ID;
            ApplyAllClothing((body, sprite), size);
        }

        EnsureBody((body, sprite), belly, organ, displacement.Displacement);
    }

    private void EnsureBody(Entity<SpriteComponent> body,
        BellyVisualsComponent belly,
        Entity<VisualOrganMarkingsComponent> organ,
        DisplacementData data)
    {
        var state = GetState(data);
        if (state == null)
            return;

        if (_visualOrganQuery.TryComp(organ, out var visual))
            EnsureLayer(body, belly, visual.Layer, data, state);

        foreach (var marking in organ.Comp.AppliedMarkings)
        {
            if (!_marking.TryGetMarking(marking, out var proto)
                || !proto.CanBeDisplaced
                || Array.IndexOf(MarkingLayers, proto.BodyPart) < 0)
                continue;

            foreach (var layer in proto.Sprites)
            {
                EnsureLayer(body, belly, layer.GetLayerID(proto.ID), data, state);
            }
        }
    }

    private void EnsureLayer(Entity<SpriteComponent> body,
        BellyVisualsComponent belly,
        object key,
        DisplacementData data,
        string state)
    {
        if (!TryGetLayer(body, key, out var index))
            return;

        if (IsOurs(body, key, state))
        {
            belly.BodyKeys.Add(key);
            return;
        }

        if (!CanDisplace(body, index))
            return;

        if (_displacement.TryAddDisplacement(data, body, index, key, out _))
            belly.BodyKeys.Add(key);
    }

    private void OnEquipmentVisualsUpdated(EquipmentVisualsUpdatedEvent args)
    {
        if (!_bellyQuery.TryComp(args.Equipee, out var belly)
            || belly.Size is not { } sizeId
            || !_proto.TryIndex(sizeId, out var size)
            || !_spriteQuery.TryComp(args.Equipee, out var sprite))
            return;

        ApplyClothingSlot((args.Equipee, sprite), args.Slot, args.RevealedLayers, size);
    }

    private void ApplyAllClothing(Entity<SpriteComponent> body, BellySizePrototype size)
    {
        if (!_slotsQuery.TryComp(body, out var slots))
            return;

        foreach (var slot in ClothingSlots)
        {
            if (slots.VisualLayerKeys.TryGetValue(slot, out var keys))
                ApplyClothingSlot(body, slot, keys, size);
        }
    }

    private void ApplyClothingSlot(Entity<SpriteComponent> body, string slot, HashSet<string> keys, BellySizePrototype size)
    {
        if (Array.IndexOf(ClothingSlots, slot) < 0 || !_inventoryQuery.TryComp(body, out var inventory))
            return;

        if (GetClothingDisplacement(body, inventory, slot, size) is not { } data)
            return;

        foreach (var key in keys.ToArray())
        {
            if (key.EndsWith(DisplacementSuffix)
                || !_sprite.LayerMapTryGet(body.AsNullable(), key, out var index, false)
                || IsSpeciesSpecific(body, index, inventory)
                || !CanDisplace(body, index))
                continue;

            if (_displacement.TryAddDisplacement(data, body, index, key, out var displacementKey))
                keys.Add(displacementKey);
        }
    }

    private DisplacementData? GetClothingDisplacement(EntityUid body,
        InventoryComponent inventory,
        string slot,
        BellySizePrototype size)
    {
        ProtoId<DisplacementDataPrototype>? id = null;

        if (GetVanillaDisplacement(body, inventory, slot) == null)
            id = size.Displacement;
        else if (slot == JumpsuitSlot && GetSex(body) == Sex.Female)
        {
            var female = inventory.FemaleDisplacements;
            if (female.ContainsKey(slot))
                id = size.FemaleJumpsuitDisplacement;
        }

        return id is { } protoId && _proto.TryIndex(protoId, out var proto) ? proto.Displacement : null;
    }

    private DisplacementData? GetVanillaDisplacement(EntityUid body, InventoryComponent inventory, string slot)
    {
        var data = inventory.Displacements.GetValueOrDefault(slot);

        switch (GetSex(body))
        {
            case Sex.Male when inventory.MaleDisplacements.Count > 0:
                data = inventory.MaleDisplacements.GetValueOrDefault(slot);
                break;
            case Sex.Female when inventory.FemaleDisplacements.Count > 0:
                data = inventory.FemaleDisplacements.GetValueOrDefault(slot);
                break;
        }

        return data;
    }

    private Sex? GetSex(EntityUid body)
    {
        return _profileQuery.TryComp(body, out var profile) ? profile.Sex : null;
    }

    private void Clear(Entity<SpriteComponent> body, BellyVisualsComponent belly)
    {
        foreach (var key in belly.BodyKeys)
        {
            if (IsOurs(body, key, null))
                _displacement.EnsureDisplacementIsNotOnSprite(body, key);
        }

        belly.BodyKeys.Clear();
        belly.Size = null;

        if (!_slotsQuery.TryComp(body, out var slots) || !_inventoryQuery.TryComp(body, out var inventory))
            return;

        foreach (var slot in ClothingSlots)
        {
            if (!slots.VisualLayerKeys.TryGetValue(slot, out var keys))
                continue;

            var vanilla = GetVanillaDisplacement(body, inventory, slot);
            foreach (var key in keys.ToArray())
            {
                if (key.EndsWith(DisplacementSuffix) || !IsOurs(body, key, null))
                    continue;

                _displacement.EnsureDisplacementIsNotOnSprite(body, key);
                keys.Remove(key + DisplacementSuffix);

                if (vanilla == null || !_sprite.LayerMapTryGet(body.AsNullable(), key, out var index, false))
                    continue;

                if (_displacement.TryAddDisplacement(vanilla, body, index, key, out var displacementKey))
                    keys.Add(displacementKey);
            }
        }
    }

    private bool TryGetLayer(Entity<SpriteComponent> body, object key, out int index)
    {
        index = -1;
        return key switch
        {
            Enum layer => _sprite.LayerMapTryGet(body.AsNullable(), layer, out index, false),
            string layer => _sprite.LayerMapTryGet(body.AsNullable(), layer, out index, false),
            _ => false,
        };
    }

    private bool IsOurs(Entity<SpriteComponent> body, object key, string? state)
    {
        if (!_sprite.LayerMapTryGet(body.AsNullable(), $"{key}{DisplacementSuffix}", out var index, false)
            || body.Comp[index] is not SpriteComponent.Layer layer
            || layer.State.Name is not { } name)
            return false;

        return state == null ? _states.Contains(name) : name == state;
    }

    private bool CanDisplace(Entity<SpriteComponent> body, int index)
    {
        var rsi = _sprite.LayerGetEffectiveRsi(body.AsNullable(), index);
        return rsi == null || rsi.Size.X == MapSize;
    }

    private static bool IsSpeciesSpecific(Entity<SpriteComponent> body, int index, InventoryComponent inventory)
    {
        return inventory.SpeciesId is { } species
               && body.Comp[index] is SpriteComponent.Layer layer
               && layer.State.Name is { } name
               && name.EndsWith(species);
    }
}
