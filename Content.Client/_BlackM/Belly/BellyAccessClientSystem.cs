using Content.Shared._BlackM.Belly;
using Robust.Shared.Player;

namespace Content.Client._BlackM.Belly;

public sealed class BellyAccessClientSystem : SharedBellyAccessSystem
{
    public bool CanUse { get; private set; }

    public event Action? AccessChanged;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<BellyAccessStateEvent>(OnState);
    }

    public override bool HasAccess(ICommonSession session)
    {
        return CanUse;
    }

    private void OnState(BellyAccessStateEvent ev)
    {
        if (CanUse == ev.Granted)
            return;

        CanUse = ev.Granted;
        AccessChanged?.Invoke();
    }
}
