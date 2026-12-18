using System.Numerics;
using Robust.Shared.ComponentTrees;
using Robust.Shared.Physics;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Shared._BlackM.Effects.Bloom;

public enum FixtureBloomShape : byte
{
    Tube,
    Bulb,
    Floor,
    Emergency,
}

[RegisterComponent]
public sealed partial class BloomLightMarkerComponent : Component, IComponentTreeEntry<BloomLightMarkerComponent>
{
    [DataField]
    public FixtureBloomShape Shape = FixtureBloomShape.Tube;

    [DataField]
    public Vector2 GlowOffset;

    [DataField]
    public Color GlowTint = Color.White;

    public EntityUid? TreeUid { get; set; }
    public DynamicTree<ComponentTreeEntry<BloomLightMarkerComponent>>? Tree { get; set; }
    public bool AddToTree => true;
    public bool TreeUpdateQueued { get; set; }
}
