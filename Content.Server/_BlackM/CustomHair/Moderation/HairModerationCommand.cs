using System.Linq;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._BlackM.CustomHair;

[AdminCommand(AdminFlags.Moderator)]
public sealed partial class HairModerationCommand : LocalizedCommands
{
    [Dependency] private IEntityManager _entities = default!;
    public override string Command => "customhairadmin";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not {} actor)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }
        if (args.Length > 1 || (args.Length == 1 && (args[0].Length is 0 or > 64 || args[0].Any(char.IsControl))))
        {
            shell.WriteError(Help);
            return;
        }
        var system = _entities.System<HairModerationSystem>();
        if (!system.Can(actor, AdminFlags.Moderator))
        {
            shell.WriteError(Loc.GetString("hair-mod-status-denied"));
            return;
        }
        if (!system.Begin(actor, false))
        {
            shell.WriteError(Loc.GetString("hair-mod-status-limited"));
            return;
        }
        try
        {
            system.Open(actor, args.Length == 1 ? args[0] : string.Empty);
        }
        finally
        {
            system.End(actor);
        }
    }
}
