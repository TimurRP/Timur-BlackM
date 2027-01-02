using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._BlackM.Kovak;

public static class KovakScenarioRoles
{
    public static readonly ProtoId<StartingGearPrototype> CanonicalOfficerGear = "KovakCanonicalOfficerGear";

    public static bool IsHiddenJob(ProtoId<JobPrototype> job) => IsHiddenJob(job.Id);

    public static bool IsHiddenJob(string jobId) => jobId is
        "HeadOfSecurity" or "Warden" or "SecurityCadet" or "Brigmedic" or "Detective";

    public static ProtoId<StartingGearPrototype>? ResolveStartingGear(
        ProtoId<JobPrototype>? job, ProtoId<StartingGearPrototype>? original, bool canonical)
    {
        return canonical && job?.Id == "SecurityOfficer" ? CanonicalOfficerGear : original;
    }
}

[ByRefEvent]
public record struct KovakScenarioStartingGearEvent(
    ProtoId<JobPrototype>? Job,
    EntityUid? Station,
    ProtoId<StartingGearPrototype> StartingGear);
