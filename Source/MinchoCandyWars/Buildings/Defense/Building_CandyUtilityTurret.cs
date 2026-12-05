using RimWorld;
using Verse;
using Verse.AI;

namespace MinchoCandyWars.Buildings.Defense;

public sealed class Building_CandyUtilityTurret : Building_TurretGun
{
    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        Map? map = Map;
        IntVec3 cell = Position;
        var faction = Faction;
        base.Destroy(mode);
        if (mode != DestroyMode.KillFinalize || map == null) return;

        CompCandyDeathBurst.FoamAt(cell, map);
        Projectile_IceCreamSplash.Splash(cell, map, faction, 4.5f, 360, 12, 18);
    }

    public override LocalTargetInfo TryFindNewTarget()
    {
        if (FindFire() is Fire fire) return fire;
        return FindEnemy();
    }

    private Fire? FindFire()
    {
        Fire? nearest = null;
        float range = AttackVerb.EffectiveRange;
        float bestDistance = range * range;
        foreach (Fire fire in Map.listerThings.ThingsInGroup(ThingRequestGroup.Fire))
        {
            int distance = Position.DistanceToSquared(fire.Position);
            if (distance > bestDistance || !AttackVerb.CanHitTarget(fire)) continue;
            nearest = fire;
            bestDistance = distance;
        }
        return nearest;
    }

    private LocalTargetInfo FindEnemy()
    {
        var enemy = AttackTargetFinder.BestShootTargetFromCurrentPosition(this,
            TargetScanFlags.NeedLOSToPawns | TargetScanFlags.NeedAutoTargetable | TargetScanFlags.LOSBlockableByGas,
            t => Projectile_IceCreamSplash.IsEnemy(t, Faction), 0f, AttackVerb.EffectiveRange);
        return enemy?.Thing ?? LocalTargetInfo.Invalid;
    }

    protected override void Tick()
    {
        // Keep tracking between shots without shortening the gun's normal cooldown.
        if (Spawned && Active && !IsStunned && burstCooldownTicksLeft > 0 && CurrentTarget.HasThing)
        {
            if (CurrentTarget.Thing is Fire { Spawned: false })
                currentTargetInt = TryFindNewTarget();
            else if (this.IsHashIntervalTick(15) && FindFire() is Fire fire)
                currentTargetInt = fire;
        }
        base.Tick();
    }

    public override void OrderAttack(LocalTargetInfo target)
    {
        if (!target.IsValid || Projectile_IceCreamSplash.IsEnemy(target.Thing, Faction))
            base.OrderAttack(target);
    }

    protected override void BeginBurst()
    {
        // Fire can appear or disappear while the turret is warming up.
        if (FindFire() is Fire fire)
            currentTargetInt = fire;
        else if (!Projectile_IceCreamSplash.IsEnemy(CurrentTarget.Thing, Faction))
            currentTargetInt = FindEnemy();

        if (currentTargetInt.IsValid) base.BeginBurst();
    }
}
