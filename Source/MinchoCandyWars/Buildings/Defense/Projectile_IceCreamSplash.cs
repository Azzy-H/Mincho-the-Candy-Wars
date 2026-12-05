using RimWorld;
using UnityEngine;
using Verse;

namespace MinchoCandyWars.Buildings.Defense;

public sealed class Projectile_IceCreamSplash : Bullet_CandyTurret
{
    private Faction? sourceFaction;

    public override void Launch(Thing launcher, Vector3 origin, LocalTargetInfo usedTarget,
        LocalTargetInfo intendedTarget, ProjectileHitFlags hitFlags, bool preventFriendlyFire = false,
        Thing? equipment = null, ThingDef? targetCoverDef = null)
    {
        sourceFaction = launcher.Faction;
        base.Launch(launcher, origin, usedTarget, intendedTarget, hitFlags, true, equipment, targetCoverDef);
    }

    internal static bool IsEnemy(Thing? target, Faction? source) =>
        target is Pawn { Spawned: true, Dead: false } && source != null && target.HostileTo(source);

    protected override void Impact(Thing? hitThing, bool blockedByShield = false)
    {
        Map map = Map;
        IntVec3 center = Position;
        base.Impact(!blockedByShield && IsEnemy(hitThing, sourceFaction) ? hitThing : null, blockedByShield);
        if (blockedByShield) return;
        Splash(center, map, sourceFaction, def.projectile.explosionRadius, 240, 3, 5);
    }

    internal static void Splash(IntVec3 center, Map map, Faction? source, float radius, int slowTicks, int minSpots, int maxSpots)
    {
        MintCreamResidue.Puff(center, map, radius);
        // Extinguishing fires removes entries from the map's live thing lists.
        var splashed = GenRadial.RadialDistinctThingsAround(center, map, radius, true).ToList();
        foreach (var thing in splashed)
        {
            if (!GenSight.LineOfSight(center, thing.Position, map, skipFirstCell: true)) continue;
            if (thing is Fire fire)
                fire.Destroy();
            else if (thing is Pawn pawn && IsEnemy(pawn, source))
                Hediff_CandyDefenseControl.ApplyIceCream(pawn, slowTicks);
        }
        MintCreamResidue.Scatter(center, map, radius, minSpots, maxSpots, showPuffs: true);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref sourceFaction, "mintSourceFaction");
    }
}
