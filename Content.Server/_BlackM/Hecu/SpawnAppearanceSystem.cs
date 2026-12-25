using System.Linq;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Humanoid.Systems;
using Content.Shared._BlackM.CustomHair;
using Content.Shared.Body;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Server._BlackM.Hecu;

public sealed partial class BlackMSpawnAppearanceSystem : EntitySystem
{
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private SharedVisualBodySystem _visualBody = default!;
    [Dependency] private CustomHairAppearanceSystem _customHair = default!;

    private static readonly ProtoId<TagPrototype> Hecu = "HECU";
    private static readonly HashSet<HumanoidVisualLayers> HairLayers =
    [
        HumanoidVisualLayers.Hair,
        HumanoidVisualLayers.FacialHair,
    ];
    private readonly HashSet<EntityUid> _spawning = new();
    private readonly HashSet<EntityUid> _hairlessSpawning = new();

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
        if (IsHairlessRole(ent.Owner))
        {
            _hairlessSpawning.Add(ent.Owner);
            return;
        }

        if (ent.Comp.Species == HumanoidCharacterProfile.DefaultSpecies &&
            (HasComp<RandomHumanoidAppearanceComponent>(ent.Owner) || HasComp<GhostRoleComponent>(ent.Owner)))
            _spawning.Add(ent.Owner);
    }

    private bool IsHairlessRole(EntityUid uid)
    {
        return _tags.HasTag(uid, Hecu) ||
               (TryComp<GhostRoleComponent>(uid, out var role) && IsHairlessJob(role.JobProto?.Id));
    }

    private static bool IsHairlessJob(string? job)
        => job is "HECU" or "BlackOpsLeader" or "BlackOpsOperative" or "BlackOpsRecon";

    private void OnApplyMarkings(Entity<HumanoidProfileComponent> ent, ref ApplyOrganMarkingsEvent args)
    {
        var hairless = _hairlessSpawning.Contains(ent.Owner);
        if (!hairless && !_spawning.Contains(ent.Owner))
            return;

        var markings = args.Markings.ToDictionary(pair => pair.Key, pair => pair.Value.ToDictionary());
        if (hairless)
        {
            ClearHair(markings);
            args = new ApplyOrganMarkingsEvent(markings);
            return;
        }

        foreach (var layers in markings.Values)
        {
            foreach (var layer in layers.Keys.ToArray())
            {
                if (layer is HumanoidVisualLayers.UndergarmentTop or HumanoidVisualLayers.UndergarmentBottom
                    or HumanoidVisualLayers.Hair or HumanoidVisualLayers.FacialHair)
                    continue;

                layers[layer] = [];
            }
        }

        args = new ApplyOrganMarkingsEvent(markings);
    }

    private static void ClearHair(Dictionary<ProtoId<OrganCategoryPrototype>,
        Dictionary<HumanoidVisualLayers, List<Marking>>> markings)
    {
        foreach (var layers in markings.Values)
        {
            foreach (var layer in HairLayers)
            {
                if (layers.ContainsKey(layer))
                    layers[layer] = [];
            }
        }

        if (!markings.TryGetValue("Head", out var head))
        {
            head = new();
            markings.Add("Head", head);
        }

        foreach (var layer in HairLayers)
            head[layer] = [];
    }

    private void OnPlayerSpawned(PlayerSpawnCompleteEvent args)
    {
        if (!IsHairlessJob(args.JobId))
            return;

        if (_visualBody.TryGatherMarkingsData(args.Mob, HairLayers, out _, out _, out var markings))
        {
            ClearHair(markings);
            _visualBody.ApplyMarkings(args.Mob, markings);
        }

        _customHair.ApplyProfile(args.Mob, args.Profile.WithCustomHairStyle((Guid?) null));
    }

    public override void Update(float frameTime)
    {
        _spawning.Clear();
        _hairlessSpawning.Clear();
    }
}
