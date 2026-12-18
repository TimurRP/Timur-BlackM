using System.Numerics;
using Content.Shared._BlackM.Effects.Bloom;
using Robust.Shared.ComponentTrees;
using Robust.Shared.Physics;

namespace Content.Client._BlackM.Effects.Bloom;

public sealed partial class BloomLightLookupSystem : ComponentTreeSystem<BloomLightLookupComponent, BloomLightMarkerComponent>
{
    protected override bool DoFrameUpdate => true;
    protected override bool DoTickUpdate => false;
    protected override bool Recursive => true;

    protected override Box2 ExtractAabb(
        in ComponentTreeEntry<BloomLightMarkerComponent> entry,
        Vector2 pos,
        Angle rot)
    {
        var extents = new Vector2(2.6f + entry.Component.GlowOffset.Length());
        return new Box2(pos - extents, pos + extents);
    }
}
