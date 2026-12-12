using Content.Shared._BlackM.CivilianClothing;
using Content.Shared.Humanoid;
using Content.Shared.Station.Systems;

namespace Content.Client.Lobby;

public sealed partial class LobbyUIController
{
    public void GiveDummyCivilianClothing(EntityUid dummy, CivilianClothingSetPrototype set, int seed, Sex sex)
    {
        EntityManager.System<StationSpawningSystem>().ApplyCivilianClothing(dummy, set, seed, sex);
    }
}
