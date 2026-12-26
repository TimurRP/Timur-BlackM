using System.Numerics;
using Content.Shared._BlackM.Shove;
using Content.Shared.Actions;
using Content.Shared.Camera;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.Shove;

public sealed partial class ShoveSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedCameraRecoilSystem _recoil = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly ShoveStyle[] RandomStyles =
    {
        ShoveStyle.Boop,
        ShoveStyle.Yeet,
        ShoveStyle.Pancake,
        ShoveStyle.Spin,
        ShoveStyle.Jelly,
    };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShoveComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ShoveComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ShoveComponent, ShoveActionEvent>(OnShove);
    }

    private void OnStartup(Entity<ShoveComponent> ent, ref ComponentStartup args)
    {
        _actions.AddAction(ent.Owner, ref ent.Comp.ActionEntity, ent.Comp.Action);
        _actions.SetUseDelay(ent.Comp.ActionEntity, GetCooldown(ent.Comp));
    }

    private void OnShutdown(Entity<ShoveComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent.Owner))
            return;

        _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
        ent.Comp.ActionEntity = null;
    }

    private void OnShove(Entity<ShoveComponent> ent, ref ShoveActionEvent args)
    {
        if (args.Handled || args.Target == ent.Owner)
            return;

        args.Handled = true;
        var comp = ent.Comp;
        _actions.SetUseDelay(comp.ActionEntity, GetCooldown(comp));

        var userPos = _transform.GetMapCoordinates(ent.Owner);
        var targetPos = _transform.GetMapCoordinates(args.Target);
        var direction = targetPos.MapId == userPos.MapId ? targetPos.Position - userPos.Position : Vector2.Zero;
        direction = Normalize(direction);

        if (comp.Pull)
            direction = -direction;

        var style = PickStyle(comp);
        ShoveOne(ent, args.Target, direction, style);

        if (comp.AreaRadius > 0f)
        {
            foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(targetPos, comp.AreaRadius))
            {
                if (mob.Owner == ent.Owner || mob.Owner == args.Target)
                    continue;

                var away = _transform.GetMapCoordinates(mob.Owner).Position - targetPos.Position;
                ShoveOne(ent, mob.Owner, away.LengthSquared() < 0.0001f ? direction : Normalize(away), PickStyle(comp));
            }
        }

        if (comp.Lunge)
            RaiseNetworkEvent(new ShoveLungeEvent(GetNetEntity(ent.Owner), direction, comp.Intensity), Filter.Pvs(ent.Owner, entityManager: EntityManager));

        var audio = AudioParams.Default.WithVariation(comp.SoundVariation);
        _audio.PlayPvs(comp.HitSound, args.Target, audio);
        _audio.PlayPvs(comp.Sound, args.Target, audio);

        if (comp.Popup && comp.Messages.Count > 0)
        {
            var message = Loc.GetString(_random.Pick(comp.Messages),
                ("user", Identity.Entity(ent.Owner, EntityManager)),
                ("target", Identity.Entity(args.Target, EntityManager)));
            _popup.PopupEntity(message, args.Target, PopupType.Medium);
        }
    }

    private void ShoveOne(Entity<ShoveComponent> ent, EntityUid target, Vector2 direction, ShoveStyle style)
    {
        var comp = ent.Comp;

        if (comp.Spread > 0f)
        {
            var angle = MathHelper.DegreesToRadians(_random.NextFloat(-comp.Spread, comp.Spread));
            direction = Vector2.Transform(direction, Matrix3x2.CreateRotation(angle));
        }

        if (comp.Knockdown > TimeSpan.Zero)
            Knockdown(target, comp.Knockdown, comp.KnockdownDelay, comp.DropItems);

        if (comp.Distance > 0f && comp.Speed > 0f)
        {
            _throwing.TryThrow(target,
                direction * comp.Distance,
                comp.Speed,
                ent.Owner,
                pushbackRatio: 0f,
                compensateFriction: true,
                recoil: false,
                animated: false,
                playSound: false,
                doSpin: false);
        }

        if (comp.CameraKick > 0f)
            _recoil.KickCamera(target, direction * 0.2f * comp.CameraKick);

        RaiseNetworkEvent(new ShoveAnimationEvent(GetNetEntity(target),
                direction,
                style,
                MathF.Max(comp.AnimationLength, 0.2f),
                comp.Intensity,
                comp.Squash,
                comp.HopHeight,
                comp.Spins),
            Filter.Pvs(target, entityManager: EntityManager));
    }

    private void Knockdown(EntityUid target, TimeSpan time, TimeSpan delay, bool drop)
    {
        if (delay <= TimeSpan.Zero)
        {
            _stun.TryKnockdown(target, time, drop: drop, force: true);
            return;
        }

        Timer.Spawn(delay, () =>
        {
            if (!TerminatingOrDeleted(target))
                _stun.TryKnockdown(target, time, drop: drop, force: true);
        });
    }

    private ShoveStyle PickStyle(ShoveComponent comp)
    {
        return comp.Style == ShoveStyle.Random ? _random.Pick(RandomStyles) : comp.Style;
    }

    private Vector2 Normalize(Vector2 direction)
    {
        if (direction.LengthSquared() > 0.0001f)
            return Vector2.Normalize(direction);

        var angle = _random.NextFloat(0f, MathF.Tau);
        return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
    }

    private static TimeSpan? GetCooldown(ShoveComponent comp)
    {
        return comp.Cooldown > TimeSpan.Zero ? comp.Cooldown : null;
    }
}
