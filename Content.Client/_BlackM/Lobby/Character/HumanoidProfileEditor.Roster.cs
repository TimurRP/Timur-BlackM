using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private static readonly ProtoId<DepartmentPrototype> ServiceDepartment = "Service";

    private static readonly HashSet<ProtoId<JobPrototype>> LobbyJobs =
    [
        "Captain", "IAA",
        "HeadOfSecurity", "Warden", "SecurityOfficer", "SecurityCadet", "Brigmedic",
        "MilitaryPolice",
        "ResearchDirector", "Scientist", "ResearchAssistant",
        "ChiefMedicalOfficer", "MedicalDoctor", "MedicalIntern",
        "Quartermaster", "CargoTechnician",
        "ChiefEngineer", "StationEngineer",
        "Chef", "Botanist", "Bartender", "Janitor",
        "Passenger",
    ];

    private IEnumerable<ProtoId<JobPrototype>> GetLobbyDepartmentRoles(DepartmentPrototype department)
    {
        return department.ID switch
        {
            "Civilian" => _prototypeManager.Index(ServiceDepartment).Roles,
            "Service" => [],
            _ => department.Roles
        };
    }
}
