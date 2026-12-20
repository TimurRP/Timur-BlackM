using System.Linq;
using Content.Shared._BlackM.Radio;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Radio;

public sealed partial class DepartmentRadioBootstrapSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private static readonly TimeSpan Lifetime = TimeSpan.FromMilliseconds(800);
    private readonly Dictionary<NetEntity, Pending> _pending = new();
    private readonly HashSet<NetEntity> _closed = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<DepartmentRadioInitialStateEvent>(OnInitialState);
        SubscribeLocalEvent<LocalPlayerAttachedEvent>(_ => Clear());
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => Clear());
    }

    private void OnInitialState(DepartmentRadioInitialStateEvent ev)
    {
        if (_player.LocalEntity is not { } actor || GetNetEntity(actor) != ev.Actor || _closed.Contains(ev.Radio))
            return;

        if (TryGetEntity(ev.Radio, out var radio) && radio is { } entity &&
            _ui.TryGetOpenUi<DepartmentRadioBoundUserInterface>(entity, DepartmentRadioUiKey.Key, out var bui) &&
            bui.IsOpened)
        {
            bui.ApplyInitialState(actor, ev.State);
            return;
        }

        var now = _timing.RealTime;
        foreach (var expired in _pending.Where(pair => pair.Value.Expires <= now).Select(pair => pair.Key).ToArray())
            _pending.Remove(expired);

        _pending[ev.Radio] = new Pending(ev.Actor, ev.State, now + Lifetime);
    }

    internal DepartmentRadioState? Take(NetEntity radio, EntityUid actor)
    {
        if (!_pending.Remove(radio, out var pending) || _closed.Contains(radio) ||
            pending.Expires <= _timing.RealTime || _player.LocalEntity != actor || GetNetEntity(actor) != pending.Actor)
            return null;

        return pending.State;
    }

    internal bool NeedsFreshRequest(NetEntity radio) => _closed.Contains(radio);

    internal void MarkClosed(NetEntity radio, bool hadState)
    {
        _pending.Remove(radio);
        if (hadState)
            _closed.Remove(radio);
        else
            _closed.Add(radio);
    }

    internal void ObserveState(NetEntity radio)
    {
        _closed.Remove(radio);
        _pending.Remove(radio);
    }

    private void Clear()
    {
        _pending.Clear();
        _closed.Clear();
    }

    private sealed record Pending(NetEntity Actor, DepartmentRadioState State, TimeSpan Expires);
}
