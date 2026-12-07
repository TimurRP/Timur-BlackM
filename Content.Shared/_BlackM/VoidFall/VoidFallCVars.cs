using Robust.Shared.Configuration;

namespace Content.Shared._BlackM.VoidFall;

[CVarDefs]
public sealed partial class VoidFallCVars
{
    public static readonly CVarDef<bool> VoidFallEnabled =
        CVarDef.Create("blackm.void_fall_enabled", true, CVar.SERVERONLY);

    public static readonly CVarDef<string> VoidFallParallaxes =
        CVarDef.Create("blackm.void_fall_parallaxes", "BlackM", CVar.SERVERONLY);

    public static readonly CVarDef<bool> VoidFallLethal =
        CVarDef.Create("blackm.void_fall_lethal", false, CVar.SERVERONLY);

    public static readonly CVarDef<float> VoidFallDamage =
        CVarDef.Create("blackm.void_fall_damage", 10f, CVar.SERVERONLY);

    public static readonly CVarDef<float> VoidFallScreamChance =
        CVarDef.Create("blackm.void_fall_scream_chance", 0.5f, CVar.SERVERONLY);
}
