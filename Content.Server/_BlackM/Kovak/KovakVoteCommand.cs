using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Shared.Console;

namespace Content.Server._BlackM.Kovak;

[AdminCommand(AdminFlags.Round)]
public sealed partial class KovakVoteCommand : LocalizedEntityCommands
{
    [Dependency] private KovakScenarioSystem _scenario = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;

    public override string Command => "kovakvote";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 0)
        {
            shell.WriteError(Help);
            return;
        }

        if (!_scenario.TryStartManualVote(out var seconds, out var error))
        {
            shell.WriteError(Loc.GetString(error));
            return;
        }

        var initiator = shell.Player?.Name ?? "Server console";
        _adminLog.Add(LogType.Vote, LogImpact.Medium, $"{initiator} initiated a manual KOVAK scenario vote ({seconds}s).");
        shell.WriteLine(Loc.GetString("cmd-kovakvote-success", ("seconds", seconds)));
    }
}
