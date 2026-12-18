using Robust.Shared.Containers;
using Robust.Shared.Random;

namespace Content.Server._BlackM.Hecu;

public sealed partial class RandomVariantSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private IRobustRandom _random = default!;

    private readonly Queue<EntityUid> _pending = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<RandomVariantComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<RandomVariantComponent> ent, ref MapInitEvent args)
    {
        _pending.Enqueue(ent.Owner);
    }

    public override void Update(float frameTime)
    {
        var count = _pending.Count;
        for (var i = 0; i < count; i++)
        {
            var uid = _pending.Dequeue();
            if (TerminatingOrDeleted(uid) ||
                !TryComp<RandomVariantComponent>(uid, out var component) ||
                component.Variants.Count == 0)
                continue;

            var prototype = _random.Pick(component.Variants);
            if (_containers.TryGetContainingContainer(uid, out var container))
            {
                _containers.Remove(uid, container, force: true);
                Del(uid);
                SpawnInContainerOrDrop(prototype, container.Owner, container.ID);
            }
            else
            {
                Spawn(prototype, Transform(uid).Coordinates);
                Del(uid);
            }
        }
    }
}
