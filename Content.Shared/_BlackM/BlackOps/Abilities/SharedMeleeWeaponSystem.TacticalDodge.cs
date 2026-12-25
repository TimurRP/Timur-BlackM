using System.Numerics;
using Content.Shared._BlackM.BlackOps;
using Content.Shared.Damage.Components;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Shared.Weapons.Melee;

public abstract partial class SharedMeleeWeaponSystem
{
    [Dependency] private TacticalDodgeSystem _tacticalDodge = default!;

    private bool AvoidsTacticalMelee(EntityUid? target, EntityUid attacker, MeleeWeaponComponent weapon, ICommonSession? session,
        Vector2? position = null, Vector2 direction = default, MapId map = default)
    {
        if (target is not { } victim || !_tacticalDodge.Avoids(victim, attacker))
            return false;

        if (_netMan.IsServer && victim != attacker && HasComp<DamageableComponent>(victim) &&
            (position is { } origin
                ? ArcRaySuccessful(victim, origin, direction.ToWorldAngle(), weapon.Angle, weapon.Range, map, attacker, session)
                : InRange(attacker, victim, weapon.Range, session)))
            _tacticalDodge.ReportMeleeAvoided(victim, attacker);

        return true;
    }
}
