using RimWorld;
using Verse;
using Verse.AI;

namespace MinchoCandyWars.Buildings.Defense;

public sealed class Building_MechaEMPTurret : Building_TurretGun
{
    private int nextBuildingScan;

    public override LocalTargetInfo TryFindNewTarget()
    {
        var enemy = AttackTargetFinder.BestShootTargetFromCurrentPosition(this,
            TargetScanFlags.NeedAutoTargetable | TargetScanFlags.NeedLOSToAll | TargetScanFlags.LOSBlockableByGas,
            t => Projectile_MechaEMP.IsEnemy(t, Faction), 0f, AttackVerb.EffectiveRange);
        if (enemy != null) return enemy.Thing;

        // Some shield generators respond to EMP without implementing IAttackTarget.
        if (Faction == null || Find.TickManager.TicksGame < nextBuildingScan) return LocalTargetInfo.Invalid;
        nextBuildingScan = Find.TickManager.TicksGame + 90;
        Building? nearest = null;
        float bestDistance = AttackVerb.EffectiveRange * AttackVerb.EffectiveRange;
        void Consider(List<Building> buildings)
        {
            foreach (var building in buildings)
            {
                float distance = Position.DistanceToSquared(building.Position);
                if (distance > bestDistance || building is IAttackTarget ||
                    !Projectile_MechaEMP.IsEnemy(building, Faction) || !Projectile_MechaEMP.RespondsToEMP(building) ||
                    !AttackVerb.CanHitTarget(building)) continue;
                bestDistance = distance;
                nearest = building;
            }
        }
        Consider(Map.listerBuildings.allBuildingsNonColonist);
        if (!Faction.IsPlayer) Consider(Map.listerBuildings.allBuildingsColonist);
        return nearest != null ? new LocalTargetInfo(nearest) : LocalTargetInfo.Invalid;
    }

    public override void OrderAttack(LocalTargetInfo targ)
    {
        if (!targ.IsValid || Projectile_MechaEMP.IsEnemy(targ.Thing, Faction)) base.OrderAttack(targ);
    }

    protected override void BeginBurst()
    {
        if (Projectile_MechaEMP.IsEnemy(CurrentTarget.Thing, Faction))
        {
            base.BeginBurst();
            return;
        }
        currentTargetInt = LocalTargetInfo.Invalid;
        if (forcedTarget.IsValid) base.OrderAttack(LocalTargetInfo.Invalid);
    }
}
