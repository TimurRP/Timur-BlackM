using Content.Server.Administration.Managers;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Verbs;
using Robust.Shared.Console;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._BlackM.CustomHair;

public sealed partial class HairModerationVerbSystem : EntitySystem
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IConsoleHost _console = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(GetHairAdminVerbs);
    }

    private void GetHairAdminVerbs(GetVerbsEvent<Verb> e)
    {
        if (!TryComp<ActorComponent>(e.User, out var admin) || !TryComp<ActorComponent>(e.Target, out var target))
            return;
        var session = admin.PlayerSession;
        if (!_admins.HasAdminFlag(session, AdminFlags.Moderator))
            return;
        var targetId = target.PlayerSession.UserId;
        e.Verbs.Add(new Verb
        {
            Text = Loc.GetString("custom-hair-admin-verb"),
            Category = VerbCategory.Admin,
            Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/gavel.svg.192dpi.png")),
            Impact = LogImpact.Low,
            Act = () =>
            {
                if (session.Channel.IsConnected && _admins.HasAdminFlag(session, AdminFlags.Moderator))
                    _console.ExecuteCommand(session, $"customhairadmin {targetId}");
            }
        });
    }
}
