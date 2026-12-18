using Content.Client.Gameplay;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.MenuBar.Widgets;
using Content.Shared._BlackM.ZenCatalyst;
using Content.Shared._BlackM.ZenIntervention;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.ZenIntervention;

public sealed partial class ZenInterventionUIController : UIController, IOnStateEntered<GameplayState>, IOnStateExited<GameplayState>
{
    [Dependency] private IEntityManager _entityManager = default!;

    private ZenInterventionBarControl? _bar;
    private ZenCatalystIndicatorControl? _catalyst;
    private ZenMenuTile? _barTile;
    private ZenMenuTile? _catalystTile;
    private GameTopMenuBar? _toolbar;

    public void OnStateEntered(GameplayState state)
    {
        var bar = new ZenInterventionBarControl();
        var catalyst = new ZenCatalystIndicatorControl();
        _bar = bar;
        _catalyst = catalyst;
        _barTile = new ZenMenuTile(bar);
        _catalystTile = new ZenMenuTile(catalyst);
        SetEndCap(_catalystTile.Backdrop, true);
    }

    internal static void SetEndCap(MenuButton tile, bool last)
    {
        var style = last ? StyleClass.ButtonOpenLeft : StyleClass.ButtonSquare;
        if (tile.HasStyleClass(style))
            return;

        tile.RemoveStyleClass(last ? StyleClass.ButtonSquare : StyleClass.ButtonOpenLeft);
        tile.AddStyleClass(style);
    }

    private void Detach()
    {
        if (_toolbar == null)
            return;

        SetEndCap(_toolbar.AHelpButton, true);
        _barTile?.Orphan();
        _catalystTile?.Orphan();
        _toolbar = null;
    }

    public void OnStateExited(GameplayState state)
    {
        Detach();
        _barTile = null;
        _catalystTile = null;
        _bar = null;
        _catalyst = null;
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_bar == null || _catalyst == null || _barTile == null || _catalystTile == null)
            return;

        var query = _entityManager.EntityQueryEnumerator<ZenInterventionComponent>();
        var hasIntervention = query.MoveNext(out _, out var comp);
        var catalystQuery = _entityManager.EntityQueryEnumerator<ZenCatalystStatusComponent>();
        var hasCatalyst = catalystQuery.MoveNext(out _, out var catalystStatus);
        var toolbar = UIManager.GetActiveUIWidgetOrNull<GameTopMenuBar>();
        if (toolbar == null || !hasIntervention && !hasCatalyst)
        {
            Detach();
            return;
        }

        if (_toolbar != toolbar)
        {
            Detach();
            _toolbar = toolbar;
            SetEndCap(toolbar.AHelpButton, false);
            toolbar.AddChild(_barTile);
            toolbar.AddChild(_catalystTile);
        }

        _barTile.Visible = hasIntervention;
        _catalystTile.Visible = hasCatalyst;
        SetEndCap(_barTile.Backdrop, !hasCatalyst);

        if (hasIntervention && comp != null)
        {
            _bar.SetState(new ZenBarState(
                comp.Level,
                comp.MaxLevel,
                comp.GainPerMinute,
                comp.BreachThreshold,
                comp.Enabled,
                comp.BreachTriggered,
                comp.WaveActive,
                comp.NextWaveTime,
                comp.WaveInterval,
                comp.BreachSpawnAmount,
                comp.InitialWaveSpawnAmount,
                comp.WaveSpawnAmount,
                comp.IntermediateBreachThresholds,
                comp.IntermediateBreachSpawnAmount));
        }
        if (hasCatalyst && catalystStatus != null)
            _catalyst.SetState(catalystStatus.Catalysts);
    }
}
