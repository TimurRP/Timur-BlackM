#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Players.JobWhitelist;
using Content.Shared.CCVar;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Station;

public sealed class BlackMJobAccessTest : GameTest
{
    private static readonly ProtoId<JobPrototype> IaaJob = "IAA";

    [Test]
    public async Task LegacyTimersAndHeadWhitelists()
    {
        await Server.WaitAssertion(() =>
        {
            var cfg = Server.CfgMan;
            var previousWhitelist = cfg.GetCVar(CCVars.GameRoleWhitelist);
            var previousTimers = cfg.GetCVar(CCVars.GameRoleTimers);
            cfg.SetCVar(CCVars.GameRoleWhitelist, true);
            cfg.SetCVar(CCVars.GameRoleTimers, true);
            try
            {
                Assert.That(cfg.GetCVar(CCVars.GameRoleTimerOverride), Is.Empty);
                var account = ServerSession!;
                var manager = Server.ResolveDependency<JobWhitelistManager>();
                var roles = SEntMan.System<SharedRoleSystem>();
                var overall = PlayTimeTrackingShared.TrackerOverall;
                var playtimes = new Dictionary<string, TimeSpan>();

                Assert.Multiple(() =>
                {
                    Check("Captain", true, "overall:1800");
                    Check("HeadOfSecurity", true, "overall:1800");
                    Check("ResearchDirector", true, "overall:1800");
                    Check("ChiefMedicalOfficer", true, "overall:1800");
                    Check("Quartermaster", true, "overall:1800");
                    Check("ChiefEngineer", true, "overall:1800");
                    Check("Chef", false, "overall:1800");
                    Check("Bartender", false, "overall:1800");
                    Check(IaaJob, true);
                    Check("Warden", false, "JobSecurityOfficer:0", "JobBrigmedic:0", "Security:0");
                    Check("SecurityOfficer", false, "Security:0");
                    Check("SecurityCadet", false, "overall:0", "Security:0");
                    Check("Brigmedic", false, "Medical:0", "Security:0");
                    Check("Scientist", false, "Science:0");
                    Check("ResearchAssistant", false, "Science:0");
                    Check("MedicalDoctor", false, "Medical:0");
                    Check("MedicalIntern", false, "Medical:0");
                    Check("StationEngineer", false, "Engineering:0");
                    Check("CargoTechnician", false);
                    Check("Botanist", false);
                    Check("Janitor", false);
                    Check("Passenger", false);

                    var iaa = roles.GetRoleRequirements(SProtoMan.Index(IaaJob))!
                        .OfType<TraitsRequirement>().Single();
                    Assert.That(iaa.Inverted && iaa.Traits.Contains("Muted"), Is.True);
                });

                void Check(ProtoId<JobPrototype> id, bool whitelisted, params string[] expectedTimers)
                {
                    var job = SProtoMan.Index(id);
                    var timers = roles.GetRoleRequirements(job) ?? [];
                    var actualTimers = timers.Select(timer => timer switch
                    {
                        OverallPlaytimeRequirement overallTime => Describe("overall", overallTime.Time, timer.Inverted),
                        DepartmentTimeRequirement departmentTime => Describe(departmentTime.Department, departmentTime.Time, timer.Inverted),
                        RoleTimeRequirement roleTime => Describe(roleTime.Role, roleTime.Time, timer.Inverted),
                        _ => null
                    }).OfType<string>();

                    Assert.That(actualTimers, Is.EquivalentTo(expectedTimers), id.Id);
                    Assert.That(job.Whitelisted, Is.EqualTo(whitelisted), id.Id);
                    Assert.That(manager.IsAllowed(account, id), Is.EqualTo(!whitelisted), id.Id);

                    var needsTime = expectedTimers.Contains("overall:1800");
                    playtimes[overall] = needsTime ? TimeSpan.FromSeconds(1799) : TimeSpan.Zero;
                    Assert.That(JobRequirements.TryRequirementsMet(job, playtimes, out _, SEntMan, SProtoMan, null),
                        Is.EqualTo(!needsTime), id.Id);

                    if (needsTime)
                    {
                        playtimes[overall] = TimeSpan.FromSeconds(1800);
                        Assert.That(JobRequirements.TryRequirementsMet(job, playtimes, out _, SEntMan, SProtoMan, null),
                            Is.True, id.Id);
                    }
                }

                static string Describe(string name, TimeSpan time, bool inverted) =>
                    FormattableString.Invariant($"{name}:{time.TotalSeconds}{(inverted ? ":max" : "")}");
            }
            finally
            {
                cfg.SetCVar(CCVars.GameRoleWhitelist, previousWhitelist);
                cfg.SetCVar(CCVars.GameRoleTimers, previousTimers);
            }
        });
    }
}
