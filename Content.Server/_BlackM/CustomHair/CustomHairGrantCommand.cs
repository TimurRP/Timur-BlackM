using System.Linq;
using Content.Server.Administration;
using Content.Server.Database;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._BlackM.CustomHair;

[AdminCommand(AdminFlags.Ban)]
public sealed partial class CustomHairGrantCommand : LocalizedCommands
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private ILogManager _logs = default!;

    public override string Command => "customhairgrant";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var actor = shell.Player;
        var service = _entities.System<HairModerationSystem>();
        if (actor != null && !service.Can(actor, AdminFlags.Ban))
        {
            shell.WriteError(Loc.GetString("cmd-customhairgrant-denied"));
            return;
        }
        if (args.Length != 2 || args[0].Length is 0 or > 64 || args[0].Any(char.IsControl) || !bool.TryParse(args[1], out var grant))
        {
            shell.WriteError(Help);
            return;
        }
        if (!service.Begin(actor, true))
        {
            shell.WriteError(Loc.GetString("hair-mod-status-limited"));
            return;
        }
        try
        {
            var account = await _db.GetHairAdminAccountAsync(args[0]);
            if (actor != null && !service.Can(actor, AdminFlags.Ban)) return;
            if (account == null)
            {
                shell.WriteError(Loc.GetString("hair-mod-status-not-found"));
                return;
            }
            var op = grant ? HairAdminOperation.Grant : HairAdminOperation.Revoke;
            var changed = await service.Change(account.UserId, actor, actor == null ? "console" : "command", op, string.Empty);
            if (actor != null && !service.Can(actor, AdminFlags.Ban)) return;
            if (!changed)
            {
                shell.WriteError(Loc.GetString("hair-mod-status-conflict"));
                return;
            }
            var effective = await _db.IsCustomHairGrantedAsync(new(account.UserId));
            if (actor == null || service.Can(actor, AdminFlags.Ban))
                shell.WriteLine(Loc.GetString("cmd-customhairgrant-done", ("name", account.Name), ("id", account.UserId.ToString()),
                    ("grant", grant.ToString()), ("effective", effective.ToString())));
        }
        catch (Exception ex)
        {
            _logs.GetSawmill("custom_hair.access").Error($"Could not finish custom hair permission operation: {ex}");
            if (actor == null || service.Can(actor, AdminFlags.Ban))
                shell.WriteError(Loc.GetString("hair-mod-status-failed"));
        }
        finally
        {
            service.End(actor);
        }
    }
}
