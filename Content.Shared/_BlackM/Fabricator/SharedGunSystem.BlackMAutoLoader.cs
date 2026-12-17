using Content.Shared.Weapons.Ranged.Components;

namespace Content.Shared.Weapons.Ranged.Systems;

public abstract partial class SharedGunSystem
{
    internal void SetBlackMAutoLoader(Entity<GunComponent> gun, bool installed)
    {
        if (installed)
            gun.Comp.AvailableModes |= SelectiveFire.FullAuto;
        else
            gun.Comp.AvailableModes &= ~SelectiveFire.FullAuto;

        gun.Comp.SelectedMode = installed ? SelectiveFire.FullAuto : SelectiveFire.SemiAuto;
        Dirty(gun);
    }
}
