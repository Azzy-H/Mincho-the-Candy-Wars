using RimWorld;
using UnityEngine;
using Verse;

namespace MinchoCandyWars.Buildings.Defense;

internal static class MintCreamResidue
{
    internal static void Puff(IntVec3 cell, Map map, float size)
    {
        var foam = FleckMaker.GetDataStatic(cell.ToVector3Shifted(), map, FleckDefOf.DustPuff, size);
        foam.instanceColor = new Color(0.56f, 0.92f, 0.82f);
        map.flecks.CreateFleck(foam);
    }

    internal static void Scatter(IntVec3 center, Map map, float radius, int minCells, int maxCells, bool showPuffs = false)
    {
        var filth = DefDatabase<ThingDef>.GetNamed("Mincho_Filth_BloodDef");
        bool Place(IntVec3 cell)
        {
            if (!cell.InBounds(map) || !cell.Standable(map) ||
                !GenSight.LineOfSight(center, cell, map, skipFirstCell: true) ||
                !FilthMaker.TryMakeFilth(cell, map, filth, 1, shouldPropagate: false)) return false;
            if (showPuffs) Puff(cell, map, 1.3f);
            return true;
        }

        int remaining = Rand.RangeInclusive(minCells, maxCells);
        if (Place(center)) remaining--;
        foreach (var cell in GenRadial.RadialCellsAround(center, radius, useCenter: false).InRandomOrder())
        {
            if (Place(cell) && --remaining == 0) break;
        }
    }
}
