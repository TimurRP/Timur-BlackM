using System.Linq;
using Content.Server.Administration;
using Content.Server.Database;
using Content.Shared.Administration;
using Robust.Server.Player;
using Robust.Shared.Console;

namespace Content.Server._BlackM.Belly;

[AdminCommand(AdminFlags.Ban)]
public sealed partial class BellyAccessCommand : LocalizedCommands
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private ILogManager _logs = default!;

    public override string Command => "bellyaccess";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 1 or > 2 || args[0].Trim().Length is 0 or > 64)
        {
            shell.WriteError(Help);
            return;
        }

        bool? grant = null;
        if (args.Length == 2)
        {
            if (!bool.TryParse(args[1], out var parsed))
            {
                shell.WriteError(Help);
                return;
            }

            grant = parsed;
        }

        var target = args[0].Trim();
        try
        {
            var located = await _locator.LookupIdByNameOrIdAsync(target);
            var current = located == null ? null : await _db.GetBellyGrantedAsync(located.UserId);
            if (located == null || current == null)
            {
                shell.WriteError(Loc.GetString("cmd-bellyaccess-not-found", ("player", target)));
                return;
            }

            var id = located.UserId;
            var name = located.Username;
            if (grant == null)
            {
                shell.WriteLine(Loc.GetString(current.Value ? "cmd-bellyaccess-status-yes" : "cmd-bellyaccess-status-no",
                    ("player", name), ("id", id.ToString())));
                return;
            }

            if (grant == current)
            {
                shell.WriteLine(Loc.GetString(current.Value ? "cmd-bellyaccess-already-yes" : "cmd-bellyaccess-already-no",
                    ("player", name)));
                return;
            }

            if (!await _entities.System<BellyAccessSystem>().SetAccess(id, grant.Value))
            {
                shell.WriteError(Loc.GetString("cmd-bellyaccess-not-found", ("player", target)));
                return;
            }

            var online = _players.TryGetSessionById(id, out _);
            shell.WriteLine(Loc.GetString(grant.Value ? "cmd-bellyaccess-granted" : "cmd-bellyaccess-revoked",
                ("player", name), ("id", id.ToString()), ("online", online ? "online" : "offline")));
            _logs.GetSawmill("belly.access").Info(
                $"{shell.Player?.Name ?? "console"} {(grant.Value ? "granted" : "revoked")} belly access for {name} ({id})");
        }
        catch (Exception ex)
        {
            _logs.GetSawmill("belly.access").Error($"Belly access command failed: {ex}");
            shell.WriteError(Loc.GetString("cmd-bellyaccess-failed"));
        }
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(_players.Sessions.Select(s => s.Name), Loc.GetString("cmd-bellyaccess-hint-player")),
            2 => CompletionResult.FromHintOptions(new[] { "true", "false" }, Loc.GetString("cmd-bellyaccess-hint-grant")),
            _ => CompletionResult.Empty,
        };
    }
}
