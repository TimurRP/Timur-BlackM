using Robust.Client.Player;
using Robust.Shared.Console;

namespace Content.Client._BlackM.SpriteOffset;

public sealed partial class FixSpriteCommand : LocalizedEntityCommands
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SpriteOffsetGuardSystem _guard = default!;

    public override string Command => "fixsprite";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (_player.LocalEntity is not { } uid)
            return;

        _guard.Reset(uid);
        shell.WriteLine(Loc.GetString("cmd-fixsprite-done"));
    }
}
