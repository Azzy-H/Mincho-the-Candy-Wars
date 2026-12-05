using RimWorld;
using UnityEngine;
using Verse;

namespace MinchoCandyWars.Buildings.Defense;

public sealed class Projectile_ChocoStick : Bullet_CandyTurret
{
    public override void Launch(Thing launcher, Vector3 origin, LocalTargetInfo usedTarget,
        LocalTargetInfo intendedTarget, ProjectileHitFlags hitFlags, bool preventFriendlyFire = false,
        Thing? equipment = null, ThingDef? targetCoverDef = null)
    {
        if (intendedTarget.Thing is not Pawn pawn || !pawn.Spawned || pawn.Map != Map)
        {
            base.Launch(launcher, origin, usedTarget, intendedTarget, hitFlags, preventFriendlyFire, equipment, targetCoverDef);
            return;
        }

        Vector3 aim = pawn.DrawPos.Yto0();
        // Pass a cell so vanilla impact resolution cannot follow the pawn after launch.
        base.Launch(launcher, origin, pawn.Position, intendedTarget, hitFlags, preventFriendlyFire, equipment, targetCoverDef);
        if (pawn.pather is { Moving: true } path && path.nextCell != pawn.Position)
        {
            float flightTicks = (aim - this.origin).MagnitudeHorizontal() / def.projectile.SpeedTilesPerTick;
            float stepSpeed = path.nextCell.DistanceTo(pawn.Position) / Mathf.Max(1f, path.nextCellCostTotal);
            Vector3 direction = (path.nextCell.ToVector3Shifted() - aim).Yto0().normalized;
            aim += direction * Mathf.Min(12f, flightTicks * stepSpeed);
        }

        Vector2 scatter = Rand.InsideUnitCircle * 1.35f;
        destination = new Vector3(Mathf.Clamp(aim.x + scatter.x, 0.001f, Map.Size.x - 0.001f),
            0f, Mathf.Clamp(aim.z + scatter.y, 0.001f, Map.Size.z - 0.001f));
        this.usedTarget = destination.ToIntVec3();
        lifetime = ticksToImpact = Mathf.Max(1, Mathf.CeilToInt(StartingTicksToImpact));
    }

    // Match the tangent of Projectile.DrawAt's screen-space parabola.
    public override Quaternion ExactRotation
    {
        get
        {
            Vector3 tangent = (destination - origin).Yto0();
            float height = Mathf.Min(def.projectile.arcHeightFactor, tangent.magnitude * 0.2f);
            tangent.z += 4f * height * (1f - 2f * DistanceCoveredFractionArc);
            return Quaternion.LookRotation(tangent);
        }
    }

    protected override void Impact(Thing? hitThing, bool blockedByShield = false)
    {
        if (hitThing is Pawn direct && (direct.Dead || launcher == null || !direct.HostileTo(launcher)))
            hitThing = null;

        if (!blockedByShield && ticksToImpact <= 0 && launcher != null)
        {
            if (hitThing is not Pawn || hitThing.Position != Position)
            {
                Thing? fallback = hitThing is Pawn ? null : hitThing ?? Position.GetEdifice(Map);
                hitThing = null;
                float nearest = float.PositiveInfinity;
                foreach (IntVec3 cell in GenRadial.RadialCellsAround(Position, 1.2f, true))
                {
                    if (!cell.InBounds(Map)) continue;
                    foreach (Thing thing in cell.GetThingList(Map))
                    {
                        if (thing is not Pawn pawn || pawn.Dead || !pawn.HostileTo(launcher)) continue;
                        float distance = cell == Position ? 0f : (cell.ToVector3Shifted() - destination).MagnitudeHorizontalSquared();
                        if (distance >= nearest || !GenSight.LineOfSight(Position, pawn.Position, Map)) continue;
                        nearest = distance;
                        hitThing = pawn;
                    }
                    if (nearest == 0f) break;
                }
                if (hitThing == null && fallback != launcher &&
                    (fallback?.Faction == null || fallback.HostileTo(launcher)))
                    hitThing = fallback;
            }
        }
        base.Impact(hitThing, blockedByShield);
    }
}
