using System.Numerics;
using Content.Client.UserInterface.Controls;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.Research;

[UsedImplicitly]
public sealed class BlackMResearchConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private BlackMResearchConsoleWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<BlackMResearchConsoleWindow>();
        _window.SetConsole(Owner);
        _window.ResearchRequested += id => SendMessage(new ConsoleUnlockTechnologyMessage(id));
        _window.ServerRequested += () => SendMessage(new ConsoleServerSelectionMessage());

        if (State is ResearchConsoleBoundInterfaceState state)
            _window.UpdateState(state);

        if (_window.Parent is { } parent && parent.Width > 0 && parent.Height > 0)
        {
            _window.Measure(parent.Size);
            var maxPosition = Vector2.Max(parent.Size - _window.DesiredSize, Vector2.Zero);
            LayoutContainer.SetPosition(_window, Vector2.Clamp(_window.Position, Vector2.Zero, maxPosition));
        }
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is ResearchConsoleBoundInterfaceState research)
            _window?.UpdateState(research);
    }

    public override void OnProtoReload(PrototypesReloadedEventArgs args)
    {
        base.OnProtoReload(args);
        if (args.WasModified<TechnologyPrototype>() || args.WasModified<TechDisciplinePrototype>())
            _window?.ReloadCatalog();
    }
}
