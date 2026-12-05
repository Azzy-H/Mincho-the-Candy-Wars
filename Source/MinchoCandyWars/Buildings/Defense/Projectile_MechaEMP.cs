using RimWorld;
using UnityEngine;
using Verse;

namespace MinchoCandyWars.Buildings.Defense;

public sealed class Projectile_MechaEMP : Bullet_CandyTurret
{
    private Faction? firingFaction;
    private bool impactingMechanoid;

    public override int DamageAmount => base.DamageAmount + (impactingMechanoid ? 5 : 0);
    public override float ArmorPenetration => impactingMechanoid ? 0.30f : base.ArmorPenetration;

    internal static bool IsEnemy(Thing? target, Faction? source) =>
        target is Pawn or Building && target.Spawned && source != null &&
        target.Faction != null && target.Faction.HostileTo(source) && target.HostileTo(source);

    internal static bool RespondsToEMP(Thing target) =>
        target is Pawn ||
        target is Building && (target.TryGetComp<CompStunnable>()?.CanBeStunnedByDamage(DamageDefOf.EMP) == true ||
                               target.TryGetComp<CompProjectileInterceptor>()?.Props.disarmedByEmpForTicks > 0);

    public override void Launch(Thing launcher, Vector3 origin, LocalTargetInfo usedTarget,
        LocalTargetInfo intendedTarget, ProjectileHitFlags hitFlags, bool preventFriendlyFire = false,
        Thing? equipment = null, ThingDef? targetCoverDef = null)
    {
        firingFaction = launcher.Faction;
        base.Launch(launcher, origin, usedTarget, intendedTarget, hitFlags, true, equipment, targetCoverDef);
    }

    protected override void Impact(Thing? hitThing, bool blockedByShield = false)
    {
        // Spread and cover can change the actual victim after launch. Treat protected hits as misses.
        if (blockedByShield || !IsEnemy(hitThing, firingFaction))
        {
            base.Impact(null, blockedByShield);
            return;
        }

        // Use the actual victim so cover and interceptions also select the correct damage.
        impactingMechanoid = hitThing is Pawn { RaceProps.IsMechanoid: true };
        base.Impact(hitThing, false);
        if (IsEnemy(hitThing, firingFaction) && RespondsToEMP(hitThing!))
            hitThing!.TakeDamage(new DamageInfo(DamageDefOf.EMP, 24f, instigator: launcher, weapon: equipmentDef));
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref firingFaction, "mechaPulseFiringFaction");
    }
}
