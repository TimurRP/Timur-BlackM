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

        args = new ApplyOrganMarkingsEvent(FilterSpawnMarkings(args.Markings, keepHair: !hairless));
    }

    private static Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> FilterSpawnMarkings(
        Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> markings,
        bool keepHair)
    {
        return markings.ToDictionary(organ => organ.Key, organ => organ.Value.ToDictionary(
            layer => layer.Key,
            layer => layer.Key is HumanoidVisualLayers.UndergarmentTop or HumanoidVisualLayers.UndergarmentBottom ||
                     keepHair && layer.Key is (HumanoidVisualLayers.Hair or HumanoidVisualLayers.FacialHair)
                ? layer.Value
                : new List<Marking>()));
    }

    private void OnPlayerSpawned(PlayerSpawnCompleteEvent args)
    {
        if (!_tags.HasTag(args.Mob, Hecu) && !IsHairlessJob(args.JobId))
            return;

        if (_visualBody.TryGatherMarkingsData(args.Mob, null, out _, out _, out var markings))
            _visualBody.ApplyMarkings(args.Mob, FilterSpawnMarkings(markings, keepHair: false));

        _customHair.ApplyProfile(args.Mob, args.Profile.WithCustomHairStyle((Guid?) null));
    }

    public override void Update(float frameTime)
    {
        _spawning.Clear();
        _hairlessSpawning.Clear();
    }
}
