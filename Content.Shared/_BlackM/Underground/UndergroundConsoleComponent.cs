namespace Content.Shared._BlackM.Underground;

[RegisterComponent]
public sealed partial class UndergroundConsoleComponent : Component
{
    [DataField]
    public string LinkId = "main";

    [DataField]
    public bool IsReturn;

    public EntityUid? MainConsole;
}

[RegisterComponent]
public sealed partial class UndergroundBoardingZoneComponent : Component
{
    [DataField]
    public string LinkId = "main";

    [DataField]
    public float HalfWidth = 1.5f;
}
