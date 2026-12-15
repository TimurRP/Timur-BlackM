using System.Linq;
using Content.Shared._BlackM.Decals;
using Content.Shared.Decals;
using Robust.Shared.GameStates;

namespace Content.Server.Decals;

public sealed partial class DecalSystem
{
    [SubscribeLocalEvent]
    private void OnWideDecalChunkAdded(ref ChunkEntityAddedEvent ev)
    {
        if (!DecalChunkQuery.TryComp(ev.Entity, out var chunk))
            return;

        foreach (var (id, decal) in chunk.Decals)
        {
            if (decal.Id == BlackMWideDecalsComponent.LogoId)
                UpdateWideDecal(ev.Root, new DecalIndex(ev.Chunk, id), decal);
        }
    }

    [SubscribeLocalEvent]
    private void OnWideDecalChunkRemoved(ref ChunkEntityRemovedEvent ev)
    {
        if (TerminatingOrDeleted(ev.Root) || !TryComp<BlackMWideDecalsComponent>(ev.Root, out var wide))
            return;

        var changed = false;
        foreach (var index in wide.Decals.Keys.ToArray())
        {
            if (index.Chunk == ev.Chunk)
                changed |= wide.Decals.Remove(index);
        }

        if (changed)
            Dirty(ev.Root, wide);
    }

    private void UpdateWideDecal(EntityUid grid, DecalIndex index, Decal? decal)
    {
        if (decal?.Id == BlackMWideDecalsComponent.LogoId)
        {
            var layer = EnsureComp<BlackMWideDecalsComponent>(grid);
            layer.Decals[index] = decal;
            Dirty(grid, layer);
        }
        else if (TryComp<BlackMWideDecalsComponent>(grid, out var wide) && wide.Decals.Remove(index))
        {
            Dirty(grid, wide);
        }
    }
}
