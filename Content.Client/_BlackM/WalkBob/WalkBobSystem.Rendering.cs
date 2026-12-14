using System.Numerics;
using Content.Shared._BlackM.WalkBob;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;

namespace Content.Client._BlackM.WalkBob;

public sealed partial class WalkBobSystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    private readonly Dictionary<EntityUid, Pose> _poses = new();
    private readonly List<DrawnPose> _drawn = new();

    private readonly record struct Pose(
        SpriteComponent Sprite,
        WalkBobComponent Bob,
        MapId Map,
        Vector2 Scale,
        Vector2 Offset,
        float Rotation);

    private readonly record struct DrawnPose(
        EntityUid Uid,
        SpriteComponent Sprite,
        SpriteComponent.Layer? Layer,
        Matrix3x2 Original,
        Matrix3x2 Written)
    {
        public void Restore()
        {
            ref var current = ref (Layer == null ? ref Sprite.LocalMatrix : ref Layer.LocalMatrix);
            if (current == Written)
                current = Original;
        }
    }

    internal void BeginDraw(MapId map)
    {
        EndDraw();
        try
        {
            foreach (var (uid, pose) in _poses)
            {
                var sprite = pose.Sprite;
                if (pose.Map != map || !sprite.Visible || sprite.LifeStage != ComponentLifeStage.Running ||
                    pose.Bob.LifeStage != ComponentLifeStage.Running || !CanAnimate(uid))
                    continue;

                SpriteComponent.Layer? layer = null;
                if (pose.Bob.TargetLayerKey is { } key && !_sprite.TryGetLayer((uid, sprite), key, out layer, false))
                    continue;

                ref var matrix = ref (layer == null ? ref sprite.LocalMatrix : ref layer.LocalMatrix);
                var animated = Matrix3x2.CreateScale(pose.Scale) * matrix * Matrix3x2.CreateRotation(pose.Rotation);
                animated.Translation = matrix.Translation + pose.Offset;

                _drawn.Add(new DrawnPose(uid, sprite, layer, matrix, animated));
                matrix = animated;
            }
        }
        catch
        {
            EndDraw();
            throw;
        }
    }

    internal void EndDraw()
    {
        foreach (var pose in _drawn)
            pose.Restore();

        _drawn.Clear();
    }

    private sealed class WalkBobOverlay(WalkBobSystem system) : Overlay
    {
        public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities | OverlaySpace.WorldSpaceBelowFOV;

        protected override void Draw(in OverlayDrawArgs args)
        {
            if (args.Space == OverlaySpace.WorldSpaceBelowEntities)
                system.BeginDraw(args.MapId);
            else
                system.EndDraw();
        }
    }
}
