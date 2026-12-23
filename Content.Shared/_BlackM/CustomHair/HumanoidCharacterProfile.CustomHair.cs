using Content.Shared._BlackM.CustomHair;

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    public Guid? CustomHairStyleId { get; private set; }
    public string? CustomHairAssetHash { get; private set; }
    public string? CustomHairBaseMarking { get; private set; }
    public int CustomHairRevision { get; private set; }

    public HumanoidCharacterProfile WithCustomHairStyle(Guid? id)
    {
        var result = new HumanoidCharacterProfile(this);
        result.SetCustomHairStyle(null);
        result.CustomHairStyleId = Species == "Human" ? id : null;
        return result;
    }

    public HumanoidCharacterProfile WithCustomHairStyle(HairStyleInfo style)
    {
        var result = new HumanoidCharacterProfile(this);
        result.SetCustomHairStyle(style);
        return result;
    }

    public void SetCustomHairStyle(HairStyleInfo? style)
    {
        if (Species != "Human")
            style = null;
        CustomHairStyleId = style?.Id;
        CustomHairAssetHash = style?.AssetHash;
        CustomHairBaseMarking = style?.BaseMarking;
        CustomHairRevision = style?.Revision ?? 0;
    }

    private void CopyCustomHairStyle(HumanoidCharacterProfile source)
    {
        if (Species != "Human")
            return;
        CustomHairStyleId = source.CustomHairStyleId;
        CustomHairAssetHash = source.CustomHairAssetHash;
        CustomHairBaseMarking = source.CustomHairBaseMarking;
        CustomHairRevision = source.CustomHairRevision;
    }
}
