using System.Linq;
using System.Numerics;
using Content.Server.Body.Components;
using Content.Server.Chat.Systems;
using Content.Server.Destructible;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Audio;
using Content.Shared.Body.Systems;
using Content.Shared.Clothing.Components;
using Content.Shared.Conveyor;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Destructible;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Gatherable;
using Content.Shared.Gatherable.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Materials;
using Content.Shared.Mining.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared._BlackM.Mining;
using Content.Shared._BlackM.Vehicles.Components;
using Content.Shared._BlackM.Vehicles.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.Mining;

public sealed partial class BMMineSteamSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAmbientSoundSystem _ambient = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    private static readonly ProtoId<DamageTypePrototype> HeatDamage = "Heat";

    private const float TickTime = 0.5f;

    private const float RewetRatio = 0.05f;

    private readonly List<(EntityUid Consumer, int Load, EntityUid Gen, BMMineGeneratorComponent Comp, float Dist, int Order)> _powerPairs = new();
    private readonly Dictionary<EntityUid, EntityUid> _powerAssignments = new();
    private readonly HashSet<Entity<BMSteamConsumerComponent>> _consumersInRange = new();

    private float _accumulator;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BMMineGeyserComponent, MapInitEvent>(OnGeyserMapInit);

        SubscribeLocalEvent<BMMineGeneratorComponent, InteractUsingEvent>(OnGeneratorInteractUsing);
        SubscribeLocalEvent<BMMineGeneratorComponent, ActivateInWorldEvent>(OnGeneratorActivate);
        SubscribeLocalEvent<BMMineGeneratorComponent, GetVerbsEvent<AlternativeVerb>>(OnGeneratorVerbs);

        SubscribeLocalEvent<BMMineConveyorComponent, MapInitEvent>(OnConveyorMapInit);
        SubscribeLocalEvent<BMMineConveyorComponent, GetVerbsEvent<AlternativeVerb>>(OnConveyorVerbs);

        SubscribeLocalEvent<BMMineLampComponent, MapInitEvent>(OnLampMapInit);
        SubscribeLocalEvent<BMMineLampComponent, ActivateInWorldEvent>(OnLampActivate);

        SubscribeLocalEvent<BMMineDeconstructableComponent, GetVerbsEvent<AlternativeVerb>>(OnDeconstructVerbs);
        SubscribeLocalEvent<BMMineDeconstructableComponent, BMMineDeconstructDoAfterEvent>(OnDeconstructDoAfter);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        UpdateGeysers();

        _accumulator += frameTime;
        if (_accumulator < TickTime)
            return;

        var dt = _accumulator;
        _accumulator = 0f;

        UpdateGenerators(dt);
        RegenGeysers(dt);
        DistributePower();
    }

    private void OnGeyserMapInit(Entity<BMMineGeyserComponent> ent, ref MapInitEvent args)
    {
        var comp = ent.Comp;
        if (comp.Reserve < 0f)
        {
            var min = Math.Max(1f, comp.ReserveMin);
            comp.MaxReserve = _random.NextFloat(min, Math.Max(min, comp.ReserveMax));
            comp.Reserve = comp.MaxReserve;
        }
        else if (comp.MaxReserve <= 0f)
        {
            comp.MaxReserve = Math.Max(1f, comp.Reserve);
        }

        SetDry(ent, comp.Reserve <= 0f);
        ScheduleEruption(comp);
    }

    private void SetDry(Entity<BMMineGeyserComponent> ent, bool dry)
    {
        ent.Comp.Dry = dry;
        if (dry && ent.Comp.Erupting)
        {
            ent.Comp.Erupting = false;
            _appearance.SetData(ent, BMSteamVisuals.Running, false);
        }

        _appearance.SetData(ent, BMGeyserVisuals.Dry, dry);
    }

    private bool DrainGeyser(Entity<BMMineGeyserComponent> ent, float amount)
    {
        if (ent.Comp.Dry)
            return false;

        ent.Comp.Reserve = Math.Max(0f, ent.Comp.Reserve - amount);
        if (ent.Comp.Reserve > 0f)
            return true;

        SetDry(ent, true);
        _audio.PlayPvs(ent.Comp.EruptSound, ent);
        return false;
    }

    private void RegenGeysers(float dt)
    {
        var query = EntityQueryEnumerator<BMMineGeyserComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var geyser, out var xform))
        {
            if (geyser.RegenRate <= 0f || geyser.Reserve >= geyser.MaxReserve || HasGeneratorOn(uid, xform, true))
                continue;

            geyser.Reserve = Math.Min(geyser.MaxReserve, geyser.Reserve + geyser.RegenRate * dt);
            if (geyser.Dry && geyser.Reserve >= geyser.MaxReserve * RewetRatio)
                SetDry((uid, geyser), false);
        }
    }

    private void ScheduleEruption(BMMineGeyserComponent comp)
    {
        var min = Math.Max(5f, comp.EruptIntervalMin);
        var max = Math.Max(min, comp.EruptIntervalMax);
        comp.NextEruption = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat(min, max));
    }

    private void UpdateGeysers()
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<BMMineGeyserComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var geyser, out var xform))
        {
            if (geyser.Dry)
                continue;

            if (geyser.Erupting)
            {
                if (now >= geyser.EruptionEnds)
                {
                    geyser.Erupting = false;
                    _appearance.SetData(uid, BMSteamVisuals.Running, false);
                    ScheduleEruption(geyser);
                    continue;
                }

                if (now >= geyser.NextBurn)
                {
                    geyser.NextBurn = now + TimeSpan.FromSeconds(Math.Max(0.1f, geyser.BurnInterval));
                    Burn(uid, geyser, xform);
                }

                continue;
            }

            if (now < geyser.NextEruption)
                continue;

            if (HasGeneratorOn(uid, xform, false))
            {
                ScheduleEruption(geyser);
                continue;
            }

            if (!DrainGeyser((uid, geyser), geyser.EruptCost))
                continue;

            geyser.Erupting = true;
            geyser.EruptionEnds = now + TimeSpan.FromSeconds(Math.Max(0.5f, geyser.EruptDuration));
            geyser.NextBurn = now;
            _appearance.SetData(uid, BMSteamVisuals.Running, true);
            _audio.PlayPvs(geyser.EruptSound, uid);
        }
    }

    private void Burn(EntityUid uid, BMMineGeyserComponent geyser, TransformComponent xform)
    {
        if (geyser.EruptHeat <= 0f)
            return;

        var heat = new DamageSpecifier(_proto.Index(HeatDamage), geyser.EruptHeat);

        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(xform.Coordinates, geyser.BurnRange))
        {
            _damageable.TryChangeDamage(mob.Owner, heat, interruptsDoAfters: true, origin: uid);
        }
    }

    private bool HasGeneratorOn(EntityUid geyser, TransformComponent xform, bool runningOnly)
    {
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        var tile = _maps.TileIndicesFor(gridUid, grid, xform.Coordinates);
        foreach (var other in _maps.GetAnchoredEntities(gridUid, grid, tile))
        {
            if (other != geyser && TryComp<BMMineGeneratorComponent>(other, out var gen) && (!runningOnly || gen.GeneratorRunning))
                return true;
        }

        return false;
    }

    private Entity<BMMineGeyserComponent>? GetGeyserUnder(EntityUid generator, TransformComponent xform)
    {
        if (!xform.Anchored || xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return null;

        var tile = _maps.TileIndicesFor(gridUid, grid, xform.Coordinates);
        foreach (var other in _maps.GetAnchoredEntities(gridUid, grid, tile))
        {
            if (other != generator && TryComp<BMMineGeyserComponent>(other, out var geyser))
                return (other, geyser);
        }

        return null;
    }

    private void OnGeneratorInteractUsing(Entity<BMMineGeneratorComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Geothermal)
            return;

        if (!TryComp<PhysicalCompositionComponent>(args.Used, out var composition))
            return;

        var perItem = MineFuelMath.PerItem(composition, ent.Comp.Fuels);
        if (perItem <= 0f)
            return;

        args.Handled = true;

        var space = ent.Comp.MaxFuel - ent.Comp.Fuel;
        var count = TryComp<StackComponent>(args.Used, out var stack) ? _stack.GetCount((args.Used, stack)) : 1;
        var take = Math.Min(count, (int) MathF.Floor(space / perItem));

        if (take <= 0)
        {
            _popup.PopupEntity(Loc.GetString("bm-gen-full"), ent, args.User);
            return;
        }

        if (stack != null && take < count)
            _stack.ReduceCount((args.Used, stack), take);
        else
            QueueDel(args.Used);

        ent.Comp.Fuel = Math.Min(ent.Comp.MaxFuel, ent.Comp.Fuel + perItem * take);

        _audio.PlayPvs(ent.Comp.FuelSound, ent);
    }

    private void OnGeneratorActivate(Entity<BMMineGeneratorComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        args.Handled = true;
        ToggleGenerator(ent, args.User);
    }

    private void ToggleGenerator(Entity<BMMineGeneratorComponent> ent, EntityUid user)
    {
        ent.Comp.Enabled = !ent.Comp.Enabled;
        _audio.PlayPvs(ent.Comp.ToggleSound, ent);

        var geyser = ent.Comp.Geothermal ? GetGeyserUnder(ent, Transform(ent)) : null;
        string? msg = null;
        if (!ent.Comp.Enabled)
            return;

        if (ent.Comp.Geothermal && geyser == null)
            msg = "bm-gen-no-geyser";
        else if (ent.Comp.Geothermal && geyser!.Value.Comp.Dry)
            msg = "bm-gen-geyser-dry";
        else if (!ent.Comp.Geothermal && ent.Comp.Fuel <= 0f)
            msg = "bm-gen-no-fuel";

        if (msg != null)
            _popup.PopupEntity(Loc.GetString(msg), ent, user);
    }

    private void OnGeneratorVerbs(Entity<BMMineGeneratorComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString(ent.Comp.Enabled ? "bm-gen-verb-off" : "bm-gen-verb-on"),
            Priority = 3,
            Act = () => ToggleGenerator(ent, user),
        });
    }

    private void UpdateGenerators(float dt)
    {
        var query = EntityQueryEnumerator<BMMineGeneratorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var gen, out var xform))
        {
            var load = gen.Capacity <= 0 ? 0f : Math.Clamp(gen.Load / (float) gen.Capacity, 0f, 1f);
            bool producing;

            if (gen.Geothermal)
            {
                var geyser = GetGeyserUnder(uid, xform);
                gen.Geyser = geyser?.Owner;
                producing = gen.Enabled && geyser is { Comp.Dry: false };

                if (producing && gen.GeneratorRunning && geyser is { } g)
                {
                    producing = DrainGeyser(g, dt * (0.25f + 0.75f * load));
                }
            }
            else
            {
                producing = gen.Enabled && gen.Fuel > 0f;
                if (producing)
                    gen.Fuel = Math.Max(0f, gen.Fuel - dt * (0.5f + 0.5f * load));
            }

            var warmup = Math.Max(0.5f, gen.WarmupTime);
            gen.Pressure = producing
                ? Math.Min(1f, gen.Pressure + dt / warmup)
                : Math.Max(0f, gen.Pressure - dt / warmup);

            var running = gen.Pressure >= gen.MinPressure;
            if (running == gen.GeneratorRunning)
                continue;

            gen.GeneratorRunning = running;
            _audio.PlayPvs(running ? gen.StartSound : gen.StopSound, uid);
            _appearance.SetData(uid, BMSteamVisuals.Running, running);
            _ambient.SetAmbience(uid, running);
            _lights.SetEnabled(uid, running);

            if (!running)
                gen.Load = 0;
        }
    }

    private void DistributePower()
    {
        _powerPairs.Clear();
        _powerAssignments.Clear();

        var gens = EntityQueryEnumerator<BMMineGeneratorComponent, TransformComponent>();
        while (gens.MoveNext(out var genUid, out var gen, out var xform))
        {
            gen.Load = 0;
            if (!gen.GeneratorRunning || !xform.Anchored || xform.MapUid == null)
                continue;

            var origin = _transform.GetWorldPosition(xform);
            _consumersInRange.Clear();
            _lookup.GetEntitiesInRange(xform.Coordinates, gen.Range, _consumersInRange);
            foreach (var consumer in _consumersInRange)
            {
                var consumerTransform = Transform(consumer.Owner);
                if (!consumerTransform.Anchored)
                    continue;

                var dist = (_transform.GetWorldPosition(consumerTransform) - origin).LengthSquared();
                _powerPairs.Add((consumer.Owner, consumer.Comp.Load, genUid, gen, dist, _powerPairs.Count));
            }
        }

        _powerPairs.Sort(static (a, b) =>
        {
            var dist = a.Dist.CompareTo(b.Dist);
            return dist != 0 ? dist : a.Order.CompareTo(b.Order);
        });
        foreach (var pair in _powerPairs)
        {
            if (pair.Comp.Load + pair.Load > pair.Comp.Capacity || !_powerAssignments.TryAdd(pair.Consumer, pair.Gen))
                continue;

            pair.Comp.Load += pair.Load;
        }

        var query = EntityQueryEnumerator<BMSteamConsumerComponent>();
        while (query.MoveNext(out var uid, out var consumer))
        {
            var powered = _powerAssignments.TryGetValue(uid, out var source);
            EntityUid? link = powered ? source : null;
            consumer.Engine = link;

            if (TryComp<BMMineWireNodeComponent>(uid, out var node) && node.Link != link)
            {
                node.Link = link;
                Dirty(uid, node);
            }

            if (consumer.Powered == powered)
                continue;

            consumer.Powered = powered;
            if (TryComp<ConveyorComponent>(uid, out var conveyor) && HasComp<BMMineConveyorComponent>(uid))
                SetConveyorPowered((uid, conveyor), powered);
        }

        _powerPairs.Clear();
        _powerAssignments.Clear();
        _consumersInRange.Clear();
    }

    private void OnConveyorMapInit(Entity<BMMineConveyorComponent> ent, ref MapInitEvent args)
    {
        if (!TryComp<ConveyorComponent>(ent, out var conveyor))
            return;

        conveyor.State = ConveyorState.Forward;
        conveyor.Powered = false;
        Dirty(ent, conveyor);
        UpdateConveyorAppearance(ent, conveyor);
    }

    private void SetConveyorPowered(Entity<ConveyorComponent> ent, bool powered)
    {
        ent.Comp.Powered = powered;
        Dirty(ent);
        UpdateConveyorAppearance(ent, ent.Comp);

        if (powered && ent.Comp.State != ConveyorState.Off)
            WakeContacts(ent);
    }

    private void UpdateConveyorAppearance(EntityUid uid, ConveyorComponent conveyor)
    {
        _appearance.SetData(uid, ConveyorVisuals.State, conveyor.Powered ? conveyor.State : ConveyorState.Off);
    }

    private void WakeContacts(EntityUid conveyor)
    {
        var contacts = _physics.GetContacts(conveyor);
        while (contacts.MoveNext(out var contact))
        {
            var other = contact.OtherEnt(conveyor);
            if (contact.OtherFixture(conveyor).Item2.Hard && contact.OtherBody(conveyor).BodyType != BodyType.Static)
                EnsureComp<ConveyedComponent>(other);

            if (HasComp<ConveyedComponent>(other))
                _physics.WakeBody(other);
        }
    }

    private void OnConveyorVerbs(Entity<BMMineConveyorComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !TryComp<ConveyorComponent>(ent, out var conveyor))
            return;

        var next = conveyor.State switch
        {
            ConveyorState.Forward => ConveyorState.Reverse,
            ConveyorState.Reverse => ConveyorState.Off,
            _ => ConveyorState.Forward,
        };

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString(next switch
            {
                ConveyorState.Forward => "bm-steam-verb-conveyor-forward",
                ConveyorState.Reverse => "bm-steam-verb-conveyor-reverse",
                _ => "bm-steam-verb-conveyor-off",
            }),
            Priority = 3,
            Act = () =>
            {
                conveyor.State = next;
                Dirty(ent, conveyor);
                UpdateConveyorAppearance(ent, conveyor);
                if (conveyor.Powered && next != ConveyorState.Off)
                    WakeContacts(ent);

                _audio.PlayPvs(new Robust.Shared.Audio.SoundPathSpecifier("/Audio/Machines/machine_switch.ogg"), ent);
            },
        });
    }

    private void OnLampMapInit(Entity<BMMineLampComponent> ent, ref MapInitEvent args)
    {
        SetLamp(ent, ent.Comp.Enabled);
    }

    private void OnLampActivate(Entity<BMMineLampComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        args.Handled = true;
        SetLamp(ent, !ent.Comp.Enabled);
        _audio.PlayPvs(ent.Comp.ToggleSound, ent);
    }

    private void SetLamp(Entity<BMMineLampComponent> ent, bool on)
    {
        ent.Comp.Enabled = on;
        _lights.SetEnabled(ent, on);
        _appearance.SetData(ent, BMMineLampVisuals.Lit, on);
    }

    private void OnDeconstructVerbs(Entity<BMMineDeconstructableComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Hands == null)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("bm-steam-verb-deconstruct"),
            Priority = -5,
            Act = () =>
            {
                var doAfter = new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(ent.Comp.Delay),
                    new BMMineDeconstructDoAfterEvent(), ent, target: ent)
                {
                    BreakOnMove = true,
                    BreakOnDamage = true,
                    NeedHand = true,
                };

                _doAfter.TryStartDoAfter(doAfter);
            },
        });
    }

    private void OnDeconstructDoAfter(Entity<BMMineDeconstructableComponent> ent, ref BMMineDeconstructDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent))
            return;

        args.Handled = true;
        if (!_proto.HasIndex<EntityPrototype>(ent.Comp.Kit))
            return;

        var coords = Transform(ent).Coordinates;
        if (TryComp<ContainerManagerComponent>(ent, out var manager))
        {
            foreach (var container in _containers.GetAllContainers(ent, manager).ToList())
            {
                // The machine owns its actions. They must be deleted with it.
                if (container.ID == ActionsContainerComponent.ContainerId)
                    continue;

                _containers.EmptyContainer(container, true, coords);
                if (container.Count != 0)
                    return;
            }
        }

        var kit = Spawn(ent.Comp.Kit, coords);
        QueueDel(ent);
        if (!_hands.TryPickupAnyHand(args.User, kit) && TryComp<StackComponent>(kit, out var stack))
            _stack.TryMergeToContacts((kit, stack, null));

        _audio.PlayPvs(new Robust.Shared.Audio.SoundPathSpecifier("/Audio/Items/deconstruct.ogg"), coords);
    }
}

public sealed partial class BMMineTurretSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    private readonly HashSet<Entity<BMAntlionComponent>> _antlions = new();
    private readonly HashSet<Entity<ActorComponent>> _actors = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BMMineTurretComponent, GunShotEvent>(OnGunShot);
    }

    private void OnGunShot(Entity<BMMineTurretComponent> ent, ref GunShotEvent args)
    {
        ent.Comp.ShotCount++;
        Dirty(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<BMMineTurretComponent, BMSteamConsumerComponent, GunComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var turret, out var consumer, out var gun, out var xform))
        {
            var active = consumer.Powered && xform.Anchored;
            if (active != turret.Active)
            {
                turret.Active = active;
                _appearance.SetData(uid, BMMineTurretVisuals.Powered, active);
                if (!active)
                    turret.Target = null;
                Dirty(uid, turret);
            }

            if (!active)
                continue;

            if (now >= turret.NextScan)
            {
                turret.NextScan = now + TimeSpan.FromSeconds(Math.Max(0.1f, turret.ScanInterval));
                var previous = turret.Target;
                turret.Target = FindTarget(uid, turret, xform);
                if (turret.Target != null && previous == null && turret.AcquireSound != null)
                    _audio.PlayPvs(turret.AcquireSound, uid);
                if (turret.Target != previous)
                    Dirty(uid, turret);
            }

            if (turret.Target is { } t && (TerminatingOrDeleted(t) || !_mobState.IsAlive(t)))
            {
                turret.Target = null;
                Dirty(uid, turret);
            }

            var step = Angle.FromDegrees(turret.RotationSpeed).Theta * frameTime;
            var from = _transform.GetWorldPosition(xform);
            Angle goal;
            if (turret.Target is { } target)
            {
                var dir = _transform.GetWorldPosition(target) - from;
                if (dir.LengthSquared() < 0.0001f)
                    continue;
                goal = dir.ToWorldAngle() - _transform.GetWorldRotation(xform);
            }
            else
            {
                goal = BMMineTurretMath.SweepGoal(turret, now, GetNetEntity(uid).Id);
                step *= 0.5;
            }

            turret.Aim = BMMineTurretMath.RotateTowards(turret.Aim, goal, step);

            if (turret.Target is not { } aimed)
                continue;

            if (gun.NextFire > now || BMMineTurretMath.Distance(turret.Aim, goal) > Angle.FromDegrees(turret.FireTolerance).Theta)
                continue;

            if (PlayerInLineOfFire(uid, turret, xform, from, _transform.GetWorldPosition(aimed)))
                continue;

            _gun.AttemptShoot(uid, (uid, gun), Transform(aimed).Coordinates, aimed);
        }
    }

    private EntityUid? FindTarget(EntityUid uid, BMMineTurretComponent turret, TransformComponent xform)
    {
        var origin = _transform.GetWorldPosition(xform);
        EntityUid? best = null;
        var bestDist = float.MaxValue;

        _antlions.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, turret.Range, _antlions);
        foreach (var antlion in _antlions)
        {
            if (!TryComp<MobStateComponent>(antlion.Owner, out var mob) || !_mobState.IsAlive(antlion.Owner, mob))
                continue;

            var dist = (_transform.GetWorldPosition(antlion.Owner) - origin).LengthSquared();
            if (dist >= bestDist)
                continue;

            if (!_interaction.InRangeUnobstructed(uid, antlion.Owner, turret.Range + 0.5f, CollisionGroup.Impassable))
                continue;

            best = antlion.Owner;
            bestDist = dist;
        }

        return best;
    }

    private bool PlayerInLineOfFire(EntityUid uid, BMMineTurretComponent turret, TransformComponent xform, Vector2 from, Vector2 to)
    {
        var seg = to - from;
        var lenSq = seg.LengthSquared();
        var range = MathF.Sqrt(lenSq) + turret.SafetyRadius;
        var safety = turret.SafetyRadius * turret.SafetyRadius;

        _actors.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, range, _actors);
        foreach (var actor in _actors)
        {
            if (actor.Owner == uid || !_mobState.IsAlive(actor.Owner))
                continue;

            var p = _transform.GetWorldPosition(actor.Owner);
            var t = Math.Clamp(Vector2.Dot(p - from, seg) / lenSq, 0f, 1f);
            var closest = from + seg * t;
            if ((p - closest).LengthSquared() <= safety)
                return true;
        }

        return false;
    }
}

public sealed partial class BMMineRefinerSystem : EntitySystem
{
    [Dependency] private SharedMaterialStorageSystem _materials = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BMMineOreRefinerComponent, GetMaterialWhitelistEvent>(OnGetWhitelist);
        SubscribeLocalEvent<BMMineOreRefinerComponent, MaterialEntityInsertedEvent>(OnInserted);
        SubscribeLocalEvent<BMMineOreRefinerComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<BMMineOreRefinerComponent> ent, ref MapInitEvent args)
    {
        _materials.UpdateMaterialWhitelist(ent);
    }

    private void OnGetWhitelist(Entity<BMMineOreRefinerComponent> ent, ref GetMaterialWhitelistEvent args)
    {
        if (args.Storage != ent.Owner)
            return;

        var extra = ent.Comp.Refines.Keys.Concat(ent.Comp.Refines.Values);
        args.Whitelist = args.Whitelist.Union(extra).ToList();
    }

    private void OnInserted(Entity<BMMineOreRefinerComponent> ent, ref MaterialEntityInsertedEvent args)
    {
        var refined = false;
        foreach (var (raw, result) in ent.Comp.Refines)
        {
            var amount = _materials.GetMaterialAmount(ent, raw.Id, localOnly: true);
            if (amount <= 0)
                continue;

            var change = new Dictionary<string, int>
            {
                { raw.Id, -amount },
                { result.Id, amount },
            };

            if (_materials.TryChangeMaterialAmount(ent.Owner, change, localOnly: true))
                refined = true;
        }

        if (!refined)
            return;

        if (ent.Comp.RefineSound != null)
            _audio.PlayPvs(ent.Comp.RefineSound, ent);
    }
}

public sealed partial class BMMineDrillSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private GatherableSystem _gatherable = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private BMCarSystem _car = default!;
    [Dependency] private BMMineSystem _mine = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedDestructibleSystem _destructible = default!;

    private static readonly ProtoId<DamageTypePrototype> SlashDamage = "Slash";
    private static readonly ProtoId<TagPrototype> OreTag = "Ore";
    private static readonly ProtoId<TagPrototype> PickaxeTag = "Pickaxe";
    private static readonly TimeSpan FeedCheckInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan DrillingHold = TimeSpan.FromSeconds(0.45);
    private const float MovingSpeed = 0.3f;

    private TimeSpan _nextFeedCheck;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BMMineDrillComponent, InteractUsingEvent>(OnInteractUsing, before: new[] { typeof(SharedStorageSystem) });
        SubscribeLocalEvent<BMMineDrillComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<BMMineDrillComponent, EntInsertedIntoContainerMessage>(OnInserted, after: new[] { typeof(BMCarSystem) });
        SubscribeLocalEvent<BMMineDrillComponent, EntRemovedFromContainerMessage>(OnRemoved, after: new[] { typeof(BMCarSystem) });
        SubscribeLocalEvent<BMMineDrillComponent, BMMineDrillToggleActionEvent>(OnToggleAction);
    }

    #region Interaction

    private void OnInteractUsing(Entity<BMMineDrillComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var perItem = FuelPerItem(ent.Comp, args.Used);
        if (perItem <= 0f)
            return;

        args.Handled = true;

        TryComp<StackComponent>(args.Used, out var stack);
        var free = ent.Comp.MaxFuel - ent.Comp.Fuel;
        var have = stack != null ? _stack.GetCount((args.Used, stack)) : 1;
        var use = Math.Min(have, (int) MathF.Floor(free / perItem));
        if (use <= 0)
        {
            _popup.PopupEntity(Loc.GetString("bm-drill-fuel-full"), ent, args.User);
            return;
        }

        if (stack != null && use < have)
            _stack.ReduceCount((args.Used, stack), use);
        else
            QueueDel(args.Used);

        ent.Comp.Fuel = Math.Min(ent.Comp.MaxFuel, ent.Comp.Fuel + perItem * use);
        _audio.PlayPvs(ent.Comp.FuelSound, ent);
    }

    private float FuelPerItem(BMMineDrillComponent drill, EntityUid item)
    {
        return TryComp<PhysicalCompositionComponent>(item, out var composition)
            ? MineFuelMath.PerItem(composition, drill.Fuels)
            : 0f;
    }

    private void OnExamined(Entity<BMMineDrillComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var percent = ent.Comp.MaxFuel > 0f ? (int) MathF.Round(ent.Comp.Fuel / ent.Comp.MaxFuel * 100f) : 0;
        args.PushMarkup(Loc.GetString("bm-drill-examine-fuel", ("percent", percent)));
    }

    private void OnInserted(Entity<BMMineDrillComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (!TryComp<BMCarComponent>(ent, out var car) || args.Container.ID != car.DriverSlotId)
            return;

        string action = ent.Comp.ToggleAction;
        if (_actions.AddAction(args.Entity, ref ent.Comp.ToggleActionEntity, action, ent.Owner))
            _actions.SetToggled(ent.Comp.ToggleActionEntity, ent.Comp.DrillOn);

        _popup.PopupEntity(Loc.GetString("bm-drill-seated"), args.Entity, args.Entity, PopupType.Medium);
    }

    private void OnRemoved(Entity<BMMineDrillComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (!TryComp<BMCarComponent>(ent, out var car) || args.Container.ID != car.DriverSlotId)
            return;

        SetHead(ent, false, null);
        if (ent.Comp.ToggleActionEntity is { } action && _actions.GetActions(args.Entity).Any(a => a.Owner == action))
            _actions.RemoveAction(args.Entity, action);
    }

    private void OnToggleAction(Entity<BMMineDrillComponent> ent, ref BMMineDrillToggleActionEvent args)
    {
        if (args.Handled || !TryComp<BMCarComponent>(ent, out var car) || _car.GetDriver(car) != args.Performer)
            return;

        args.Handled = true;

        if (!ent.Comp.DrillOn && car.Engine == BMCarEngineState.Off)
        {
            _popup.PopupEntity(Loc.GetString("bm-drill-head-no-engine"), ent, args.Performer);
            return;
        }

        SetHead(ent, !ent.Comp.DrillOn, args.Performer);
    }

    private void SetHead(Entity<BMMineDrillComponent> ent, bool on, EntityUid? user)
    {
        if (ent.Comp.DrillOn == on)
            return;

        ent.Comp.DrillOn = on;
        _actions.SetToggled(ent.Comp.ToggleActionEntity, on);
        _audio.PlayPvs(ent.Comp.HeadOnSound, ent);

        if (user != null)
            _popup.PopupEntity(Loc.GetString(on ? "bm-drill-head-on" : "bm-drill-head-off"), ent, user.Value);
    }

    #endregion

    #region Update

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var feedCheck = now >= _nextFeedCheck;
        if (feedCheck)
            _nextFeedCheck = now + FeedCheckInterval;

        var query = EntityQueryEnumerator<BMMineDrillComponent, BMCarComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var drill, out var car, out var xform))
        {
            var ent = new Entity<BMMineDrillComponent>(uid, drill);

            if (car.Engine == BMCarEngineState.Off)
            {
                SetHead(ent, false, null);
                SetState(ent, BMMineDrillState.Off);
                continue;
            }

            if (feedCheck && drill.Fuel < drill.AutoFeedBelow)
                TryAutoFeed(ent);

            var moving = TryComp<PhysicsComponent>(uid, out var body) && body.LinearVelocity.LengthSquared() > MovingSpeed * MovingSpeed;
            var burn = drill.IdleBurn + (moving ? drill.MoveBurn : 0f) + (drill.DrillOn ? drill.HeadBurn : 0f);
            if (!Burn(ent, burn * frameTime))
            {
                Stall(ent, car);
                continue;
            }

            if (car.Engine != BMCarEngineState.Running)
            {
                SetState(ent, BMMineDrillState.Idle);
                continue;
            }

            if (now >= drill.NextCut)
            {
                drill.NextCut = now + TimeSpan.FromSeconds(drill.CutInterval);
                if (xform.GridUid is { } gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
                    Work(ent, car, xform, gridUid, grid, now);
            }

            BMMineDrillState state;
            if (!drill.DrillOn)
                state = moving ? BMMineDrillState.Moving : BMMineDrillState.Idle;
            else if (now < drill.LastWork + DrillingHold)
                state = BMMineDrillState.Drilling;
            else
                state = moving ? BMMineDrillState.SpinningMoving : BMMineDrillState.Spinning;

            SetState(ent, state);
        }
    }

    private bool Burn(Entity<BMMineDrillComponent> ent, float amount)
    {
        ent.Comp.Fuel = Math.Max(0f, ent.Comp.Fuel - amount);
        if (ent.Comp.Fuel > 0f)
            return true;

        TryAutoFeed(ent);
        return ent.Comp.Fuel > 0f;
    }

    private void Stall(Entity<BMMineDrillComponent> ent, BMCarComponent car)
    {
        car.Engine = BMCarEngineState.Off;
        Dirty(ent.Owner, car);
        SetState(ent, BMMineDrillState.Off);
        _audio.PlayPvs(ent.Comp.StallSound, ent);

        if (_car.GetDriver(car) is { } driver)
            _popup.PopupEntity(Loc.GetString("bm-drill-no-fuel"), ent, driver, PopupType.MediumCaution);
        else
            _popup.PopupEntity(Loc.GetString("bm-drill-no-fuel"), ent, PopupType.Medium);
    }

    private bool TryAutoFeed(Entity<BMMineDrillComponent> ent)
    {
        if (!TryComp<StorageComponent>(ent, out var storage))
            return false;

        foreach (var item in storage.Container.ContainedEntities)
        {
            var perItem = FuelPerItem(ent.Comp, item);
            if (perItem <= 0f || ent.Comp.Fuel + perItem > ent.Comp.MaxFuel)
                continue;

            if (TryComp<StackComponent>(item, out var stack) && _stack.GetCount((item, stack)) > 1)
                _stack.ReduceCount((item, stack), 1);
            else
                QueueDel(item);

            ent.Comp.Fuel += perItem;
            _audio.PlayPvs(ent.Comp.FuelSound, ent);
            return true;
        }

        return false;
    }

    private void SetState(Entity<BMMineDrillComponent> ent, BMMineDrillState state)
    {
        if (ent.Comp.State == state)
            return;

        ent.Comp.State = state;
        _appearance.SetData(ent, BMMineDrillVisuals.State, state);
    }

    #endregion

    #region Drilling

    private void Work(Entity<BMMineDrillComponent> ent, BMCarComponent car, TransformComponent xform, EntityUid gridUid, MapGridComponent grid, TimeSpan now)
    {
        var drill = ent.Comp;
        var (worldPos, worldRot) = _transform.GetWorldPositionRotation(xform);
        var forward = worldRot.ToWorldVec();
        var right = new Vector2(-forward.Y, forward.X);

        if (!drill.DrillOn)
        {
            CollectLoose(ent, worldPos + forward * drill.CutStart, now);
            return;
        }

        var headWorld = worldPos + forward * ((drill.CutStart + drill.CutReach) * 0.5f);
        var headTile = _maps.WorldToTile(gridUid, grid, headWorld);
        var span = (int) MathF.Ceiling(Math.Max(drill.CutReach - drill.CutStart, drill.CutHalfWidth * 2f) * 0.5f) + 1;

        var rocks = new List<(EntityUid Rock, float Along)>();
        for (var dx = -span; dx <= span; dx++)
        {
            for (var dy = -span; dy <= span; dy++)
            {
                var tile = new Vector2i(headTile.X + dx, headTile.Y + dy);
                var center = _maps.GridTileToWorldPos(gridUid, grid, tile);
                var offset = center - worldPos;
                var along = Vector2.Dot(offset, forward);
                if (along < drill.CutStart || along > drill.CutReach)
                    continue;

                if (MathF.Abs(Vector2.Dot(offset, right)) > drill.CutHalfWidth)
                    continue;

                if (FindRock(gridUid, grid, tile) is { } rock)
                    rocks.Add((rock, along));
            }
        }

        if (rocks.Count > 0)
        {
            rocks.Sort((a, b) => a.Along.CompareTo(b.Along));
            if (rocks.Count > drill.RocksPerCut)
                rocks.RemoveRange(drill.RocksPerCut, rocks.Count - drill.RocksPerCut);

            CutRocks(ent, rocks, now);
        }

        Grind(ent, car, worldPos, forward, right, now);
        CollectLoose(ent, worldPos + forward * drill.CutStart, now);
    }

    private EntityUid? FindRock(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        foreach (var other in _maps.GetAnchoredEntities(gridUid, grid, tile))
        {
            if (IsRock(other))
                return other;
        }

        return null;
    }

    private bool IsRock(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid) || HasComp<BMMineDrillCutComponent>(uid) || HasComp<GodmodeComponent>(uid))
            return false;

        if (HasComp<BMMineRockComponent>(uid))
            return true;

        if (TryComp<GatherableComponent>(uid, out var gatherable)
            && gatherable.ToolWhitelist?.Tags is { } tags
            && tags.Contains(PickaxeTag))
            return true;

        return (HasComp<OreVeinComponent>(uid) || HasComp<MiningScannerViewableComponent>(uid))
               && HasComp<DestructibleComponent>(uid);
    }

    private void CutRocks(Entity<BMMineDrillComponent> ent, List<(EntityUid Rock, float Along)> rocks, TimeSpan now)
    {
        var drops = new HashSet<EntityUid>();
        var before = new HashSet<EntityUid>();
        var nearby = new HashSet<Entity<ItemComponent>>();
        var cut = 0;
        var other = 0;
        foreach (var (rock, _) in rocks)
        {
            if (TerminatingOrDeleted(rock))
                continue;

            if (!Burn(ent, ent.Comp.RockBurn))
                break;

            var coords = Transform(rock).Coordinates;
            before.Clear();
            nearby.Clear();
            _lookup.GetEntitiesInRange(coords, 0.9f, nearby);
            foreach (var item in nearby)
            {
                before.Add(item.Owner);
            }

            var mineRock = HasComp<BMMineRockComponent>(rock);
            EnsureComp<BMMineDrillCutComponent>(rock);
            if (HasComp<GatherableComponent>(rock))
                _gatherable.Gather(rock, ent.Owner);
            else
                _destructible.DestroyEntity(rock);

            if (mineRock)
                cut++;
            else
                other++;

            nearby.Clear();
            _lookup.GetEntitiesInRange(coords, 0.9f, nearby);
            foreach (var item in nearby)
            {
                if (!before.Contains(item.Owner))
                    drops.Add(item.Owner);
            }
        }

        if (cut == 0 && other == 0)
            return;

        ent.Comp.LastWork = now;

        ent.Comp.RockCounter += cut;
        var per = Math.Max(1, ent.Comp.RocksPerStress);
        if (ent.Comp.RockCounter >= per)
        {
            _mine.AddDrillStress(ent.Owner, ent.Comp.RockCounter / per);
            ent.Comp.RockCounter %= per;
        }

        if (now >= ent.Comp.NextDrillSound)
        {
            ent.Comp.NextDrillSound = now + TimeSpan.FromSeconds(ent.Comp.DrillSoundInterval);
            _audio.PlayPvs(ent.Comp.DrillSound, ent);
        }

        StoreItems(ent, drops, now);
    }

    private void Grind(Entity<BMMineDrillComponent> ent, BMCarComponent car, Vector2 worldPos, Vector2 forward, Vector2 right, TimeSpan now)
    {
        var drill = ent.Comp;
        if (drill.GrindDamage <= 0f || now < drill.NextGrind)
            return;

        var mid = (drill.CutStart + drill.CutReach) * 0.5f;
        var head = new MapCoordinates(worldPos + forward * mid, Transform(ent).MapID);
        var radius = MathF.Max(drill.CutReach - drill.CutStart, drill.CutHalfWidth * 2f) * 0.5f + 0.3f;

        var victims = new List<EntityUid>();
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(head, radius))
        {
            if (_car.IsOccupant(car, mob.Owner) || _container.IsEntityInContainer(mob.Owner))
                continue;

            var offset = _transform.GetWorldPosition(mob.Owner) - worldPos;
            var along = Vector2.Dot(offset, forward);
            if (along < drill.CutStart + 0.6f || along > drill.CutReach + 0.2f)
                continue;

            if (MathF.Abs(Vector2.Dot(offset, right)) > drill.CutHalfWidth - 0.3f)
                continue;

            victims.Add(mob.Owner);
        }

        if (victims.Count == 0)
            return;

        drill.NextGrind = now + TimeSpan.FromSeconds(drill.GrindInterval);
        drill.LastWork = now;
        var damage = new DamageSpecifier(_proto.Index(SlashDamage), drill.GrindDamage);
        foreach (var victim in victims)
        {
            _damageable.TryChangeDamage(victim, damage, origin: _car.GetDriver(car) ?? ent.Owner);
        }

        _audio.PlayPvs(drill.DrillSound, ent);
    }

    private void CollectLoose(Entity<BMMineDrillComponent> ent, Vector2 point, TimeSpan now)
    {
        var coords = new MapCoordinates(point, Transform(ent).MapID);
        var loose = new List<EntityUid>();
        foreach (var item in _lookup.GetEntitiesInRange<ItemComponent>(coords, ent.Comp.CollectRadius))
        {
            if (!_tag.HasTag(item.Owner, OreTag) || _container.IsEntityInContainer(item.Owner) || Transform(item.Owner).Anchored)
                continue;

            loose.Add(item.Owner);
        }

        if (loose.Count > 0)
            StoreItems(ent, loose, now);
    }

    private void StoreItems(Entity<BMMineDrillComponent> ent, IEnumerable<EntityUid> items, TimeSpan now)
    {
        if (!TryComp<StorageComponent>(ent, out var storage))
            return;

        var full = false;
        foreach (var item in items)
        {
            if (TerminatingOrDeleted(item) || _container.IsEntityInContainer(item))
                continue;

            if (!_storage.Insert(ent.Owner, item, out _, storageComp: storage, playSound: false))
            {
                if (_tag.HasTag(item, OreTag))
                    full = true;
                continue;
            }

            if (!TerminatingOrDeleted(item) && !_container.IsEntityInContainer(item))
                full = true;
        }

        if (full && now >= ent.Comp.NextFullPopup)
        {
            ent.Comp.NextFullPopup = now + TimeSpan.FromSeconds(5);
            _popup.PopupEntity(Loc.GetString("bm-drill-storage-full"), ent, PopupType.MediumCaution);
        }
    }

    #endregion
}

public sealed partial class BMMineCanarySystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private BMMineSystem _mine = default!;

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(2);

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<BMMineCanaryComponent>();
        while (query.MoveNext(out var uid, out var canary))
        {
            if (now >= canary.NextCheck)
            {
                canary.NextCheck = now + CheckInterval;
                var ratio = _mine.GetStressRatio(uid, out var pending);
                var mood = pending || ratio >= canary.PanicRatio ? BMCanaryMood.Panic
                    : ratio >= canary.NervousRatio ? BMCanaryMood.Nervous
                    : BMCanaryMood.Calm;

                if (mood != canary.Mood)
                {
                    var worse = mood > canary.Mood;
                    canary.Mood = mood;
                    _appearance.SetData(uid, BMCanaryVisuals.Mood, mood);

                    if (worse)
                        canary.NextChirp = now;
                }
            }

            if (now < canary.NextChirp)
                continue;

            _audio.PlayPvs(canary.ChirpSound, uid);
            var (min, max) = canary.Mood switch
            {
                BMCanaryMood.Panic => (0.8f, 1.4f),
                BMCanaryMood.Nervous => (3.5f, 6f),
                _ => (25f, 50f),
            };
            canary.NextChirp = now + TimeSpan.FromSeconds(_random.NextFloat(min, max));
        }
    }
}

public sealed partial class CollapseGasSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedInternalsSystem _internals = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private BMMineSystem _mine = default!;

    private const int SeedSearch = 6;

    private static readonly Vector2i[] Adjacent =
    {
        new(1, 0),
        new(-1, 0),
        new(0, 1),
        new(0, -1),
    };

    private readonly Dictionary<Vector2i, bool> _free = new();
    private readonly Dictionary<Vector2i, float> _next = new();
    private readonly HashSet<Entity<RespiratorComponent>> _nearby = new();
    private readonly Dictionary<string, bool> _maskProtects = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CollapseGasComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<CollapseGasComponent> ent, ref MapInitEvent args)
    {
        var now = _timing.CurTime;
        ent.Comp.StartTime = now;
        ent.Comp.NextStep = now + ent.Comp.StepInterval;
        ent.Comp.NextDamage = now + ent.Comp.DamageInterval;

        if (!TryGetGrid(ent, out var gridUid, out var grid))
            return;

        _free.Clear();
        var center = _maps.TileIndicesFor(gridUid, grid, Transform(ent).Coordinates);
        var radius = ent.Comp.SeedRadius;
        var seeds = new List<(Vector2i Tile, float Weight)>();
        for (var x = -SeedSearch; x <= SeedSearch; x++)
        {
            for (var y = -SeedSearch; y <= SeedSearch; y++)
            {
                var offset = new Vector2i(x, y);
                var distance = offset.Length;
                if (distance > radius || !IsFree(gridUid, grid, center + offset))
                    continue;

                seeds.Add((center + offset, 1f - distance / (radius + 1f)));
            }
        }

        if (seeds.Count == 0)
        {
            var nearest = Nearest(gridUid, grid, center);
            if (nearest == null)
            {
                QueueDel(ent);
                return;
            }

            seeds.Add((nearest.Value, 1f));
        }

        var total = seeds.Sum(s => s.Weight);
        foreach (var (tile, weight) in seeds)
        {
            ent.Comp.Cells[tile] = ent.Comp.Volume * weight / total;
        }

        Publish(ent);
    }

    private Vector2i? Nearest(EntityUid gridUid, MapGridComponent grid, Vector2i center)
    {
        Vector2i? best = null;
        var bestDistance = float.MaxValue;
        for (var x = -SeedSearch; x <= SeedSearch; x++)
        {
            for (var y = -SeedSearch; y <= SeedSearch; y++)
            {
                var offset = new Vector2i(x, y);
                var distance = offset.Length;
                if (distance >= bestDistance || !IsFree(gridUid, grid, center + offset))
                    continue;

                best = center + offset;
                bestDistance = distance;
            }
        }

        return best;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var clouds = EntityQueryEnumerator<CollapseGasComponent>();
        while (clouds.MoveNext(out var uid, out var gas))
        {
            if (now >= gas.NextStep)
            {
                gas.NextStep = now + gas.StepInterval;
                Step((uid, gas), now);
            }

            if (now >= gas.NextDamage)
            {
                gas.NextDamage = now + gas.DamageInterval;
                Expose((uid, gas), now);
            }
        }
    }

    private void Step(Entity<CollapseGasComponent> ent, TimeSpan now)
    {
        var gas = ent.Comp;
        if (gas.Cells.Count == 0 || !TryGetGrid(ent, out var gridUid, out var grid))
        {
            QueueDel(ent);
            return;
        }

        _free.Clear();
        _next.Clear();
        foreach (var (tile, density) in gas.Cells)
        {
            _next[tile] = _next.GetValueOrDefault(tile) + density;
        }

        foreach (var (tile, density) in gas.Cells)
        {
            var open = 0;
            foreach (var step in Adjacent)
            {
                if (IsFree(gridUid, grid, tile + step))
                    open++;
            }

            if (!IsFree(gridUid, grid, tile))
            {
                _next[tile] -= density;
                if (open == 0)
                    continue;

                foreach (var step in Adjacent)
                {
                    var target = tile + step;
                    if (IsFree(gridUid, grid, target))
                        _next[target] = _next.GetValueOrDefault(target) + density / open;
                }

                continue;
            }

            foreach (var step in Adjacent)
            {
                var target = tile + step;
                if (!IsFree(gridUid, grid, target))
                    continue;

                var other = gas.Cells.GetValueOrDefault(target);
                if (density <= other)
                    continue;

                var flow = (density - other) * gas.Spread;
                _next[tile] -= flow;
                _next[target] = _next.GetValueOrDefault(target) + flow;
            }
        }

        var age = (float) (now - gas.StartTime).TotalSeconds;
        var keep = 1f - (age > gas.Lifetime ? gas.FadeDecay : gas.Decay);
        gas.Cells.Clear();
        foreach (var (tile, density) in _next)
        {
            var value = density * keep;
            if (value >= gas.MinDensity)
                gas.Cells[tile] = value;
        }

        if (gas.Cells.Count > gas.MaxTiles)
        {
            foreach (var tile in gas.Cells.OrderBy(c => c.Value).Take(gas.Cells.Count - gas.MaxTiles).Select(c => c.Key).ToList())
            {
                gas.Cells.Remove(tile);
            }
        }

        if (gas.Cells.Count == 0)
        {
            QueueDel(ent);
            return;
        }

        Publish(ent);
    }

    private void Expose(Entity<CollapseGasComponent> ent, TimeSpan now)
    {
        var gas = ent.Comp;
        if (gas.Cells.Count == 0 || !TryGetGrid(ent, out var gridUid, out var grid))
            return;

        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        foreach (var tile in gas.Cells.Keys)
        {
            minX = Math.Min(minX, tile.X);
            minY = Math.Min(minY, tile.Y);
            maxX = Math.Max(maxX, tile.X);
            maxY = Math.Max(maxY, tile.Y);
        }

        var bounds = new Box2(minX, minY, maxX + 1, maxY + 1);
        _nearby.Clear();
        _lookup.GetEntitiesInRange(new EntityCoordinates(gridUid, bounds.Center), bounds.Size.Length() / 2f + 0.5f, _nearby);
        foreach (var mob in _nearby)
        {
            if (_mobState.IsDead(mob))
                continue;

            var tile = _maps.TileIndicesFor(gridUid, grid, Transform(mob).Coordinates);
            if (!gas.Cells.TryGetValue(tile, out var density) || density < gas.DamageThreshold || HasProtection(mob))
                continue;

            var strength = Math.Min(density, gas.MaxDamageDensity);
            _damage.TryChangeDamage(mob.Owner, gas.Damage * strength, interruptsDoAfters: false);

            if (!_mobState.IsAlive(mob))
                continue;

            if (_random.Prob(Math.Min(1f, gas.CoughChance * strength)))
                _chat.TryEmoteWithChat(mob, gas.CoughEmote);

            if (gas.Warned.TryGetValue(mob, out var last) && now < last + gas.WarningCooldown)
                continue;

            gas.Warned[mob] = now;
            _popup.PopupEntity(Loc.GetString(strength >= 0.7f ? "bm-collapse-gas-heavy" : "bm-collapse-gas-light"),
                mob, mob, strength >= 0.7f ? PopupType.MediumCaution : PopupType.SmallCaution);
        }

        _nearby.Clear();
    }

    private void Publish(Entity<CollapseGasComponent> ent)
    {
        var gas = ent.Comp;
        gas.Tiles.Clear();
        gas.Levels.Clear();
        foreach (var (tile, density) in gas.Cells)
        {
            gas.Tiles.Add(tile);
            gas.Levels.Add(CollapseGasMath.Encode(density));
        }

        Dirty(ent);
    }

    private bool TryGetGrid(EntityUid uid, out EntityUid gridUid, out MapGridComponent grid)
    {
        gridUid = default;
        grid = default!;
        if (Transform(uid).GridUid is not { } found || !TryComp(found, out MapGridComponent? comp))
            return false;

        gridUid = found;
        grid = comp;
        return true;
    }

    private bool IsFree(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        if (_free.TryGetValue(tile, out var free))
            return free;

        free = _mine.IsTileFree(gridUid, grid, tile);
        _free[tile] = free;
        return free;
    }

    public bool HasProtection(EntityUid mob)
    {
        if (_internals.AreInternalsWorking(mob))
            return true;

        if (!_inventory.TryGetSlotEntity(mob, "mask", out var worn) ||
            TryComp<MaskComponent>(worn, out var mask) && mask.IsToggled ||
            MetaData(worn.Value).EntityPrototype is not { } proto)
            return false;

        if (_maskProtects.TryGetValue(proto.ID, out var cached))
            return cached;

        var protects = false;
        foreach (var (id, _) in _prototypes.EnumerateAllParents<EntityPrototype>(proto.ID, includeSelf: true))
        {
            if (id is not ("ClothingMaskGas" or "ClothingMaskGasChameleon"))
                continue;

            protects = true;
            break;
        }

        _maskProtects[proto.ID] = protects;
        return protects;
    }
}
