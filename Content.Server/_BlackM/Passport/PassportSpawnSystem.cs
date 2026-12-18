using Content.Shared._BlackM.Passport;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._BlackM.Passport;

public sealed partial class PassportSpawnSystem : EntitySystem
{
    [Dependency] private PassportSystem _passport = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private IRobustRandom _random = default!;

    private static readonly ProtoId<PassportJobsPrototype> PassportJobs = "PassportJobsDefault";
    private static readonly string[] CityKeys =
    [
        "passport-city-1",
        "passport-city-2",
        "passport-city-3",
        "passport-city-4",
    ];

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawnComplete);
        SubscribeLocalEvent<PassportComponent, EntGotInsertedIntoContainerMessage>(OnPassportEquipped);
    }

    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent args)
    {
        if (args.JobId == null || !ProtoMan.TryIndex<JobPrototype>(args.JobId, out var job) || !GetsPassport(job))
            return;

        if (_inventory.TryGetSlotEntity(args.Mob, PassportSystem.InventorySlot, out var equipped)
            && TryComp<PassportComponent>(equipped, out var equippedPassport))
        {
            FillPassport((equipped.Value, equippedPassport), args.Mob, job);
            return;
        }

        foreach (var held in _hands.EnumerateHeld(args.Mob))
        {
            if (!TryComp<PassportComponent>(held, out var heldPassport))
                continue;

            FillPassport((held, heldPassport), args.Mob, job);
            return;
        }

        var (firstName, surname) = SplitName(args.Mob);
        _passport.SpawnAndGivePassport(args.Mob, firstName, surname, job.LocalizedName, _random.Pick(CityKeys), job.ID);
    }

    private void OnPassportEquipped(EntityUid uid, PassportComponent component, EntGotInsertedIntoContainerMessage args)
    {
        if (component.IsBound || args.Container.ID != PassportSystem.InventorySlot)
            return;

        var wearer = args.Container.Owner;
        if (_mind.TryGetMind(wearer, out var mind, out _)
            && _jobs.MindTryGetJob(mind, out var job)
            && GetsPassport(job))
        {
            FillPassport((uid, component), wearer, job);
        }
    }

    private bool GetsPassport(JobPrototype job)
    {
        return ProtoMan.Resolve(PassportJobs, out var passportJobs) && passportJobs.Jobs.Contains(job.ID);
    }

    private void FillPassport(Entity<PassportComponent> passport, EntityUid wearer, JobPrototype job)
    {
        if (passport.Comp.IsBound)
            return;

        var (firstName, surname) = SplitName(wearer);
        _passport.FillPassport(passport, wearer, firstName, surname, job.LocalizedName, _random.Pick(CityKeys), passport.Comp, job.ID);
    }

    private (string FirstName, string Surname) SplitName(EntityUid wearer)
    {
        var name = Name(wearer);
        var lastSpace = name.LastIndexOf(' ');
        return lastSpace > 0 ? (name[..lastSpace], name[(lastSpace + 1)..]) : (name, string.Empty);
    }
}
