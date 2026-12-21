using Content.Server.Administration.Logs;
using Content.Server.Power.Components;
using Content.Shared.Ame.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Database;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.Power;

public sealed partial class BlackMStandaloneAmeSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IAdminLogManager _log = default!;

    private const string Slot = SharedAmeControllerComponent.FuelSlotId;

    public override void Initialize()
    {
        SubscribeLocalEvent<BlackMStandaloneAmeComponent, MapInitEvent>(OnInit);
        SubscribeLocalEvent<BlackMStandaloneAmeComponent, BoundUIOpenedEvent>(OnOpen);
        SubscribeLocalEvent<BlackMStandaloneAmeComponent, UiButtonPressedMessage>(OnButton);
        SubscribeLocalEvent<BlackMStandaloneAmeComponent, EntInsertedIntoContainerMessage>(OnSlotChanged);
        SubscribeLocalEvent<BlackMStandaloneAmeComponent, EntRemovedFromContainerMessage>(OnSlotChanged);
        SubscribeLocalEvent<BlackMStandaloneAmeComponent, AnchorStateChangedEvent>(OnAnchor);
    }

    private void OnInit(EntityUid uid, BlackMStandaloneAmeComponent comp, MapInitEvent args)
    {
        comp.Injection = Math.Max(comp.Injection, 0);
        var resume = comp.InjectionEnabled && comp.Injection > 0 && Transform(uid).Anchored && Fuel(uid) is { FuelAmount: > 0 };
        SetRunning(uid, comp, resume);
    }

    private void OnOpen(EntityUid uid, BlackMStandaloneAmeComponent comp, BoundUIOpenedEvent args) => Refresh(uid, comp);

    private void OnAnchor(EntityUid uid, BlackMStandaloneAmeComponent comp, ref AnchorStateChangedEvent args)
    {
        if (!args.Anchored)
            SetRunning(uid, comp, false);
        else
            Refresh(uid, comp);
    }

    private void OnSlotChanged(EntityUid uid, BlackMStandaloneAmeComponent comp, ContainerModifiedMessage args)
    {
        if (args.Container.ID != Slot || !comp.Initialized)
            return;

        if (comp.InjectionEnabled && Fuel(uid) == null)
            SetRunning(uid, comp, false);
        else
            Refresh(uid, comp);
    }

    private AmeFuelContainerComponent? Fuel(EntityUid uid)
    {
        return _slots.TryGetSlot(uid, Slot, out var slot) && TryComp<AmeFuelContainerComponent>(slot.Item, out var fuel) ? fuel : null;
    }

    private void OnButton(EntityUid uid, BlackMStandaloneAmeComponent comp, UiButtonPressedMessage msg)
    {
        if (!Exists(msg.Actor) || !_slots.TryGetSlot(uid, Slot, out var slot))
            return;

        if (msg.Button == UiButton.Eject)
        {
            if (!comp.InjectionEnabled)
                _slots.TryEjectToHands(uid, slot, msg.Actor);
            return;
        }

        if (!Transform(uid).Anchored)
            return;

        switch (msg.Button)
        {
            case UiButton.ToggleInjection:
                if (!comp.InjectionEnabled && (comp.Injection == 0 || Fuel(uid) is not { FuelAmount: > 0 }))
                    return;
                SetRunning(uid, comp, !comp.InjectionEnabled);
                break;
            case UiButton.IncreaseFuel:
            case UiButton.DecreaseFuel:
                var step = msg.Button == UiButton.IncreaseFuel ? 1 : -1;
                SetInjection(uid, comp, (int)Math.Clamp((long)comp.Injection + step, 0, int.MaxValue), msg.Actor);
                return;
            default:
                return;
        }

        _log.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(msg.Actor):player} adjusted {ToPrettyString(uid)}: injection {comp.Injection}, running {comp.InjectionEnabled}");
    }

    private void SetInjection(EntityUid uid, BlackMStandaloneAmeComponent comp, int amount, EntityUid actor)
    {
        if (comp.Injection == amount)
            return;

        comp.Injection = amount;
        if (amount == 0 && comp.InjectionEnabled)
            SetRunning(uid, comp, false);
        else
            Refresh(uid, comp);

        _log.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(actor):player} set {ToPrettyString(uid)} injection to {amount}");
    }

    private void SetRunning(EntityUid uid, BlackMStandaloneAmeComponent comp, bool running)
    {
        comp.InjectionEnabled = running;
        comp.NextPulse = _timing.CurTime;
        _slots.SetLock(uid, Slot, running);
        if (!running && TryComp<PowerSupplierComponent>(uid, out var supplier))
            supplier.MaxSupply = 0;
        _appearance.SetData(uid, AmeControllerVisuals.DisplayState, running ? AmeControllerState.On : AmeControllerState.Off);
        Refresh(uid, comp);
    }

    private static float Output(int units) => units <= 0 ? 0 : MathF.Max(0, 200000f * MathF.Log10(2f * units));

    private void Refresh(EntityUid uid, BlackMStandaloneAmeComponent comp)
    {
        var anchored = Transform(uid).Anchored;
        var fuel = Fuel(uid);
        var actual = TryComp<PowerSupplierComponent>(uid, out var supplier) ? supplier.CurrentSupply : 0;
        _ui.SetUiState(uid, AmeControllerUiKey.Key, new AmeControllerBoundUserInterfaceState(
            anchored, anchored, comp.InjectionEnabled, fuel != null, fuel?.FuelAmount ?? 0, comp.Injection,
            1, actual / 1000, Output(comp.Injection) / 1000));
        comp.NextDisplay = _timing.CurTime + TimeSpan.FromSeconds(2);
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<BlackMStandaloneAmeComponent, PowerSupplierComponent>();
        while (query.MoveNext(out var uid, out var comp, out var supplier))
        {
            if (!comp.InjectionEnabled || now < comp.NextPulse)
            {
                if (now >= comp.NextDisplay && _ui.IsUiOpen(uid, AmeControllerUiKey.Key))
                    Refresh(uid, comp);
                continue;
            }

            if (comp.Injection <= 0 || !Transform(uid).Anchored || !_slots.TryGetSlot(uid, Slot, out var slot) ||
                slot.Item is not { } jar || !TryComp<AmeFuelContainerComponent>(jar, out var fuel) || fuel.FuelAmount <= 0)
            {
                SetRunning(uid, comp, false);
                continue;
            }

            var units = Math.Min(comp.Injection, fuel.FuelAmount);
            comp.NextPulse = now + comp.Period;
            supplier.MaxSupply = Output(units);
            if (units > 0)
            {
                fuel.FuelAmount -= units;
                Dirty(jar, fuel);
                _audio.PlayPvs(comp.PulseSound, uid);
            }

            Refresh(uid, comp);
        }
    }
}
