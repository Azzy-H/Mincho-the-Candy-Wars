using RimWorld;
using UnityEngine;
using Verse;

namespace MinchoCandyWars.Buildings.Defense;

public sealed class CandyTurretProjectileProperties : ProjectileProperties
{
    public float muzzleOffset;
    public List<float> barrelOffsets = new();
    public float muzzleFlashScale;
}

public class Bullet_CandyTurret : Bullet
{
    public override void Launch(Thing launcher, Vector3 origin, LocalTargetInfo usedTarget,
        LocalTargetInfo intendedTarget, ProjectileHitFlags hitFlags, bool preventFriendlyFire = false,
        Thing? equipment = null, ThingDef? targetCoverDef = null)
    {
        if (launcher is Building_TurretGun turret && def.projectile is CandyTurretProjectileProperties props)
        {
            // Instant first shots can precede this tick's TurretTopTick.
            turret.Top.ForceFaceTarget(intendedTarget);
            int barrel = 0;
            if (props.barrelOffsets.Count > 1)
            {
                var magazine = turret.GetComp<CompRefuelable>();
                float spent = magazine.Props.fuelCapacity - magazine.Fuel;
                barrel = Mathf.Max(0, Mathf.RoundToInt(spent / turret.AttackVerb.verbProps.consumeFuelPerShot))
                    % props.barrelOffsets.Count;
            }

            Vector2 pivot = turret.def.building.turretTopOffset;
            var barrelTip = new Vector3(props.barrelOffsets[barrel], 0f, props.muzzleOffset);
            Vector3 delta = new Vector3(pivot.x, 0f, pivot.y) + barrelTip.RotatedBy(turret.Top.CurRotation);
            float intendedDistance = (intendedTarget.Cell.ToVector3Shifted() - origin).MagnitudeHorizontal();
            float usedDistance = (usedTarget.Cell.ToVector3Shifted() - origin).MagnitudeHorizontal();
            origin += Vector3.ClampMagnitude(delta, 0.8f * Mathf.Min(intendedDistance, usedDistance));
            if (props.muzzleFlashScale > 0f)
                FleckMaker.Static(origin, turret.Map, FleckDefOf.ShotFlash, props.muzzleFlashScale);
        }

        base.Launch(launcher, origin, usedTarget, intendedTarget, hitFlags, preventFriendlyFire, equipment, targetCoverDef);
    }
}
