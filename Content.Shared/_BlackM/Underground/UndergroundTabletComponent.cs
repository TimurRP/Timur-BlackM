namespace Content.Shared._BlackM.Underground;

[RegisterComponent]
public sealed partial class UndergroundTabletComponent : Component
{
    public EntityUid? Console;
    public long Generation;
    public TimeSpan NextLocatorPing;
}
