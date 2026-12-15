using System.Linq;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Humanoid.Systems;
using Content.Shared.Body;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Server._BlackM.Hecu;

public sealed partial class BlackMSpawnAppearanceSystem : EntitySystem
{
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private SharedVisualBodySystem _visualBody = default!;

    private static readonly ProtoId<TagPrototype> Hecu = "HECU";
    private readonly HashSet<EntityUid> _spawning = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<HumanoidProfileComponent, MapInitEvent>(OnMapInit,
            before: [typeof(RandomHumanoidAppearanceSystem)]);
        SubscribeLocalEvent<HumanoidProfileComponent, ApplyOrganMarkingsEvent>(OnApplyMarkings,
            before: [typeof(BodySystem)]);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawned);
    }

    private void OnMapInit(Entity<HumanoidProfileComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Species == HumanoidCharacterProfile.DefaultSpecies &&
            (HasComp<RandomHumanoidAppearanceComponent>(ent.Owner) || HasComp<GhostRoleComponent>(ent.Owner)))
            _spawning.Add(ent.Owner);
    }

    private void OnApplyMarkings(Entity<HumanoidProfileComponent> ent, ref ApplyOrganMarkingsEvent args)
    {
        if (!_spawning.Contains(ent.Owner))
            return;

        var hecu = _tags.HasTag(ent.Owner, Hecu);
        var markings = args.Markings.ToDictionary(pair => pair.Key, pair => pair.Value.ToDictionary());
        foreach (var layers in markings.Values)
        {
            foreach (var layer in layers.Keys.ToArray())
            {
                if (layer is HumanoidVisualLayers.UndergarmentTop or HumanoidVisualLayers.UndergarmentBottom)
                    continue;

                if (!hecu && (layer is HumanoidVisualLayers.Hair or HumanoidVisualLayers.FacialHair))
                    continue;

                layers[layer] = [];
            }
        }

        args = new ApplyOrganMarkingsEvent(markings);
    }

    private void OnPlayerSpawned(PlayerSpawnCompleteEvent args)
    {
        if (args.JobId != "HECU")
            return;

        _visualBody.ApplyMarkings(args.Mob, new()
        {
            ["Head"] = new()
            {
                [HumanoidVisualLayers.HeadTop] = [],
                [HumanoidVisualLayers.HeadSide] = [],
                [HumanoidVisualLayers.Hair] = [],
                [HumanoidVisualLayers.FacialHair] = [],
            },
            ["Torso"] = new() { [HumanoidVisualLayers.Special] = [] },
        });
    }

    public override void Update(float frameTime)
    {
        _spawning.Clear();
    }
}
