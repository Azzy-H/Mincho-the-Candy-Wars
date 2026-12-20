using RimWorld;
using Verse;

namespace MinchoCandyWars.Review;

[StaticConstructorOnStartup]
public static class BedFacilitiesSetup
{
    static BedFacilitiesSetup()
    {
        var table = DefDatabase<ThingDef>.GetNamed("EndTable");
        var dresser = DefDatabase<ThingDef>.GetNamed("Dresser");
        var candyTable = DefDatabase<ThingDef>.GetNamed("MCW_EndTable");
        var cabinet = DefDatabase<ThingDef>.GetNamed("MCW_Cabinet");

        foreach (var def in DefDatabase<ThingDef>.AllDefsListForReading)
        {
            var links = def.GetCompProperties<CompProperties_AffectedByFacilities>()?.linkableFacilities;
            if (links == null) continue;
            if (links.Contains(table) && !links.Contains(candyTable)) links.Add(candyTable);
            if (links.Contains(dresser) && !links.Contains(cabinet)) links.Add(cabinet);
        }

        // 正向表在 Def 解析后才补齐，复用两个设施已有的组件重建反向表。
        candyTable.GetCompProperties<CompProperties_Facility>().ResolveReferences(candyTable);
        cabinet.GetCompProperties<CompProperties_Facility>().ResolveReferences(cabinet);
    }
}
