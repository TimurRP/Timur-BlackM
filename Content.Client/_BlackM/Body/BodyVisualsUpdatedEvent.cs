namespace Content.Client._BlackM.Body;

public sealed class BodyVisualsUpdatedEvent(EntityUid body, EntityUid organ, bool removed) : EntityEventArgs
{
    public readonly EntityUid Body = body;
    public readonly EntityUid Organ = organ;
    public readonly bool Removed = removed;
}
