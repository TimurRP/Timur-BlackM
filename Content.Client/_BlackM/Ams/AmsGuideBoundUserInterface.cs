using Robust.Client.UserInterface;

namespace Content.Client._BlackM.Ams;

public sealed class AmsGuideBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    protected override void Open()
    {
        base.Open();
        this.CreateWindow<AmsGuideWindow>();
    }
}
