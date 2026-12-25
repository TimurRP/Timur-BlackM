using Robust.Shared.Configuration;

namespace Content.Shared._BlackM.Guidebook;

[CVarDefs]
public sealed class FieldManualCVars
{
    public static readonly CVarDef<string> SeenProfiles =
        CVarDef.Create("blackm.guide.seen_profiles", "", CVar.CLIENTONLY | CVar.ARCHIVE);
}
