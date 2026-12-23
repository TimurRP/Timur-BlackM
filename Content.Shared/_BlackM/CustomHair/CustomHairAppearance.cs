using Content.Shared.Body;
using Content.Shared.Preferences;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Network;

namespace Content.Shared._BlackM.CustomHair;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class CustomHairAppearanceComponent : Component
{
    [DataField, AutoNetworkedField] public Guid StyleId;
    [DataField, AutoNetworkedField] public string AssetHash = string.Empty;
    [DataField, AutoNetworkedField] public int Revision;
}

public sealed class CustomHairAppearanceChangedEvent(EntityUid head) : EntityEventArgs
{
    public readonly EntityUid Head = head;
}

public sealed partial class CustomHairAppearanceSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<OrganComponent, BodyRelayedEvent<OrganCopyAppearanceEvent>>(OnCopy);
    }

    public void ApplyProfile(EntityUid body, HumanoidCharacterProfile profile)
    {
        if ((_net.IsClient && !IsClientSide(body)) ||
            !_containers.TryGetContainer(body, BodyComponent.ContainerID, out var organs))
            return;

        foreach (var head in organs.ContainedEntities)
        {
            if (!IsHumanHead(head))
                continue;

            if (profile.Species == "Human" && profile.CustomHairStyleId is {} id)
                SetAppearance(head, id, profile.CustomHairAssetHash, profile.CustomHairRevision);
            else
                SetAppearance(head, Guid.Empty, null, 0);
            return;
        }
    }

    private void OnCopy(Entity<OrganComponent> ent, ref BodyRelayedEvent<OrganCopyAppearanceEvent> args)
    {
        var source = args.Args.Organ;
        if ((_net.IsClient && !IsClientSide(ent.Owner)) || !IsHumanHead(ent.Owner) || !IsHumanHead(source))
            return;

        if (TryComp<CustomHairAppearanceComponent>(source, out var other))
            SetAppearance(ent.Owner, other.StyleId, other.AssetHash, other.Revision);
        else
            SetAppearance(ent.Owner, Guid.Empty, null, 0);
    }

    private bool IsHumanHead(EntityUid uid) => MetaData(uid).EntityPrototype?.ID == "OrganHumanHead";

    public void SetAppearance(EntityUid head, Guid id, string? hash, int revision)
    {
        if (id == Guid.Empty || string.IsNullOrEmpty(hash) || revision <= 0)
        {
            id = Guid.Empty;
            hash = string.Empty;
            revision = 0;
        }

        if (!TryComp<CustomHairAppearanceComponent>(head, out var appearance))
        {
            if (id == Guid.Empty)
                return;
            appearance = EnsureComp<CustomHairAppearanceComponent>(head);
        }

        if (appearance.StyleId == id && appearance.AssetHash == hash && appearance.Revision == revision)
            return;

        appearance.StyleId = id;
        appearance.AssetHash = hash;
        appearance.Revision = revision;
        Dirty(head, appearance);
        RaiseLocalEvent(new CustomHairAppearanceChangedEvent(head));
    }
}
