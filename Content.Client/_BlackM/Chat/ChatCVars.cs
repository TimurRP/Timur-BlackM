using Robust.Shared.Configuration;

namespace Content.Client._BlackM.Chat;

[CVarDefs]
public static class ChatCVars
{
    public static readonly CVarDef<bool> Modern =
        CVarDef.Create("blackm.chat.modern", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<int> Delay =
        CVarDef.Create("blackm.chat.delay", 3, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> Opacity =
        CVarDef.Create("blackm.chat.opacity", 0f, CVar.CLIENTONLY | CVar.ARCHIVE);
}
