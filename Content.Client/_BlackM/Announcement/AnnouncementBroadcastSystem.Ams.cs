using Content.Client._BlackM.WelcomeMessage;
using Content.Client.Resources;
using Content.Shared._BlackM.Elevator;
using Content.Shared._BlackM.ZenIntervention;
using Robust.Client.Player;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._BlackM.Announcement;

/// <summary>Persistent evacuation channel. Ordinary portable broadcasts still have their own transient queue.</summary>
public sealed partial class AnnouncementBroadcastSystem
{
    [Dependency] private IPlayerManager _player = default!;

    private EntityUid? _hudSource;
    private WelcomeMessageControl? _evacCard;
    private string? _lastLocation;

    private void UpdateAmsHud()
    {
        if (!_welcome.InGameplay || _player.LocalEntity is not { } player ||
            HasComp<EvacuationObserverComponent>(player))
        {
            ClearAmsHud();
            return;
        }

        ZenInterventionComponent? state;
        if (_hudSource is not { } uid || !TryComp(uid, out state))
        {
            var query = EntityQueryEnumerator<ZenInterventionComponent>();
            if (!query.MoveNext(out var found, out state))
            {
                ClearAmsHud();
                return;
            }
            _hudSource = found;
        }

        if (_welcome.GetParent() is not { } parent)
            return;

        if (state.AmsEvacuationLocation is not { } location)
        {
            ClearEvacuationCard();
            return;
        }

        if (_evacCard?.Parent == parent && _lastLocation == location)
            return;

        ClearEvacuationCard();
        _lastLocation = location;
        var portrait = WelcomeMessageSystem.CropPortrait(_res.GetTexture(FallbackPortrait), new Vector2i(4, 0), new Vector2i(24, 18));
        var msg = new HudMessage(Loc.GetString("ams-hud-sender"), Loc.GetString("ams-hud-title"),
            Loc.GetString("ams-hud-elevator", ("location", location)), portrait, null, 0f, Color.FromHex("#ffb34e"));
        _evacCard = new WelcomeMessageControl(msg, _welcome.GetFonts(), parent.Width, parent.UIScale, pinned: true);
        parent.AddChild(_evacCard);
        LayoutContainer.SetAnchorPreset(_evacCard, LayoutContainer.LayoutPreset.CenterLeft);
        LayoutContainer.SetGrowHorizontal(_evacCard, LayoutContainer.GrowDirection.End);
        // Keep the normal broadcaster lane at center-left free for other simultaneous messages.
        LayoutContainer.SetGrowVertical(_evacCard, LayoutContainer.GrowDirection.End);
        LayoutContainer.SetMarginLeft(_evacCard, WelcomeMessageControl.LeftMargin);
        LayoutContainer.SetMarginRight(_evacCard, WelcomeMessageControl.LeftMargin);
        LayoutContainer.SetMarginTop(_evacCard, 64f);
        LayoutContainer.SetMarginBottom(_evacCard, 64f);
    }

    private void ClearEvacuationCard()
    {
        _evacCard?.ForceClose();
        _evacCard?.Orphan();
        _evacCard?.Dispose();
        _evacCard = null;
        _lastLocation = null;
    }

    private void ClearAmsHud()
    {
        ClearEvacuationCard();
    }
}
