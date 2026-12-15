using System.Numerics;
using Content.Shared._BlackM.Decals;
using Content.Shared.Decals;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client.Decals.Overlays;

public sealed partial class DecalOverlay
{
    private bool TryGetDecalTexture(string id, out (Texture Texture, bool SnapCardinals) cache)
    {
        if (_cachedTextures.TryGetValue(id, out cache))
            return true;

        if (!_prototypeManager.TryIndex<DecalPrototype>(id, out var prototype))
            return false;

        cache = (_sprites.Frame0(prototype.Sprite), prototype.SnapCardinals);
        _cachedTextures[id] = cache;
        return true;
    }

    private void CollectWideDecals(EntityUid grid, Box2 bounds)
    {
        if (!_entManager.TryGetComponent(grid, out BlackMWideDecalsComponent? layer))
            return;

        foreach (var (index, copy) in layer.Decals)
        {
            var decal = copy;
            var sourceLoaded = false;
            if (_chunkEntities.TryGetChunk(grid, index.Chunk, out var chunk) &&
                _decalQuery.TryComp(chunk.Value.Owner, out var source))
            {
                if (!source.Decals.TryGetValue(index.Id, out decal) || decal.Id != BlackMWideDecalsComponent.LogoId)
                    continue;

                sourceLoaded = true;
            }

            if (TryGetDecalTexture(decal.Id, out var cache) &&
                ShouldDrawWideDecal(decal, cache.Texture.Size, bounds, sourceLoaded))
                _decals.Add((index, decal));
        }
    }

    internal static bool ShouldDrawWideDecal(Decal decal, Vector2i textureSize, Box2 bounds, bool sourceLoaded)
    {
        if (sourceLoaded && bounds.Contains(decal.Coordinates))
            return false;

        return WideDecalQuad(decal.Coordinates, textureSize, decal.Angle).CalcBoundingBox().Intersects(bounds);
    }

    internal static Box2Rotated WideDecalQuad(Vector2 anchor, Vector2i textureSize, Angle angle)
    {
        var quad = Box2.FromDimensions(anchor, textureSize / (float) EyeManager.PixelsPerMeter);
        return new Box2Rotated(quad, angle, quad.Center);
    }
}
