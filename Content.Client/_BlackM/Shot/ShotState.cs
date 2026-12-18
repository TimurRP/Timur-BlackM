using System.Numerics;
using Content.Shared._BlackM.Shot;
using Robust.Client.GameObjects;
using Robust.Shared.Map;

namespace Content.Client._BlackM.Shot;

public sealed class ShotState
{
    public ShotComponent Comp = default!;
    public MapId Map;
    public Vector2 Pos;
    public Vector2 Dir;
    public float Dist;
    public bool HasTrail;
    public SpriteComponent? Sprite;
    public Vector2 SpriteOffset;
}
