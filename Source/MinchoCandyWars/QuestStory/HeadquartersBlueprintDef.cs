using RimWorld;
using Verse;
namespace MinchoCandyWars.QuestStory;

// Data exported from the user's headquarters save; only buildings, materials, floors and roofs.
public class HeadquartersBlueprintDef : Def
{
    public List<HeadquartersBuilding> buildings = new();
    public List<HeadquartersCell> cells = new();
    static ThingDef? ResolveBlueprintThing(string name)
    {
        var def = DefDatabase<ThingDef>.GetNamedSilentFail(name);
        if (def != null) return def;
        // 缺少 Royalty/Biotech DLC 时，用原版化合燃料发电机替代缺失电源，确保炮塔供电。
        if (name is "UnstablePowerCell" or "ToxifierGenerator")
            return DefDatabase<ThingDef>.GetNamedSilentFail("ChemfuelPoweredGenerator");
        return null;
    }

    public void Generate(Map map, Faction faction)
    {
        var center = map.Center;
        IntVec3 At(int x, int z) => center + new IntVec3(x, 0, z);
        var clear = new HashSet<IntVec3>();
        foreach (var c in cells)
        {
            var cell = At(c.x, c.z);
            if (cell.InBounds(map)) clear.Add(cell);
        }
        foreach (var entry in buildings)
        {
            var def = ResolveBlueprintThing(entry.thing);
            if (def == null) continue;
            var rect = GenAdj.OccupiedRect(At(entry.x, entry.z), new Rot4(entry.rotation), def.size);
            if (!rect.Cells.All(c => c.InBounds(map))) continue;
            foreach (var cell in rect) clear.Add(cell);
        }
        void Clear(IntVec3 cell)
        {
            if (!cell.InBounds(map)) return;
            foreach (var thing in cell.GetThingList(map).ToList())
                if (thing is Building || thing is Plant || thing.def.category == ThingCategory.Item)
                { if (thing.def.destroyable) thing.Destroy(DestroyMode.Vanish); else thing.DeSpawn(); }
            map.roofGrid.SetRoof(cell, null);
            map.terrainGrid.SetTerrain(cell, TerrainDefOf.Concrete);
            map.terrainGrid.RemoveTempTerrain(cell, preventDestroyEffects: true);
        }
        foreach (var cell in clear) Clear(cell);
        foreach (var entry in cells)
        {
            var cell = At(entry.x, entry.z);
            if (!cell.InBounds(map)) continue;
            var terrain = DefDatabase<TerrainDef>.GetNamedSilentFail(entry.terrain) ?? TerrainDefOf.Concrete;
            map.terrainGrid.SetTerrain(cell, terrain);
            if (entry.roof) map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
        }
        foreach (var entry in buildings)
        {
            var def = ResolveBlueprintThing(entry.thing);
            if (def == null) continue;
            var pos = At(entry.x, entry.z);
            var rot = new Rot4(entry.rotation);
            if (!GenAdj.OccupiedRect(pos, rot, def.size).Cells.All(c => c.InBounds(map))) continue;
            var stuff = def == ThingDefOf.Wall ? ThingDefOf.Plasteel : def.MadeFromStuff ? (DefDatabase<ThingDef>.GetNamedSilentFail(entry.stuff) ?? ThingDefOf.Steel) : null;
            var thing = ThingMaker.MakeThing(def, stuff);
            if (def.CanHaveFaction) thing.SetFaction(faction);
            GenSpawn.Spawn(thing, pos, map, rot);
            if (entry.thing != def.defName && def.defName == "ChemfuelPoweredGenerator"
                && thing.TryGetComp<CompRefuelable>() is { } fuel)
                fuel.Refuel(fuel.Props.fuelCapacity - fuel.Fuel);
        }
        // The same five-cell approaches continue from the user's perimeter to every map edge.
        foreach (var direction in GenAdj.CardinalDirections)
            for (int distance = HeadquartersLayout.Radius + 1; ; distance++)
            {
                var middle = center + direction * distance;
                if (!middle.InBounds(map)) break;
                for (int side = -2; side <= 2; side++)
                {
                    var cell = middle + new IntVec3(direction.z * side, 0, direction.x * side);
                    if (cell.InBounds(map)) Clear(cell);
                }
            }
        // 蓝图本身已自带主电网，先建立一次电网连接并按整网收支核算：只对未入网、孤立电源网或总发电量不足的子网补齐暗线，避免无谓铺设重复导线。
        var equipment = map.listerThings.AllThings.OfType<Building>()
            .Where(t => t.Faction == faction && t.TryGetComp<CompPowerTrader>() != null).ToList();
        map.powerNetManager.UpdatePowerNetsAndConnections_First();
        foreach (var plant in equipment.Select(b => b.TryGetComp<CompPowerPlant>()).OfType<CompPowerPlant>())
            plant.UpdateDesiredPowerOutput();

        var netBalance = new Dictionary<PowerNet, float>();
        PowerNet? mainNet = null;
        int mainNetSize = 0;
        foreach (var b in equipment)
        {
            var trader = b.TryGetComp<CompPowerTrader>();
            var net = trader?.PowerNet;
            if (trader == null || net == null) continue;
            float delta = b.TryGetComp<CompPowerPlant>() is { } plant ? plant.PowerOutput : -trader.Props.PowerConsumption;
            netBalance[net] = (netBalance.TryGetValue(net, out float cur) ? cur : 0f) + delta;
            if (net.powerComps.Count > mainNetSize) { mainNetSize = net.powerComps.Count; mainNet = net; }
        }

        var needBridge = new List<Building>();
        foreach (var b in equipment)
        {
            var trader = b.TryGetComp<CompPowerTrader>();
            if (trader == null) continue;
            var net = trader.PowerNet;
            bool isolatedPlant = net != null && net != mainNet && b.TryGetComp<CompPowerPlant>() != null;
            bool deficitNet = net == null || (netBalance.TryGetValue(net, out float bal) && bal < 0f);
            if (isolatedPlant || deficitNet)
                needBridge.Add(b);
        }
        if (needBridge.Count > 0)
        {
            var wires = new HashSet<IntVec3>();
            for (int x = -56; x <= 56; x++) foreach (int z in new[] { -8, 8 }) wires.Add(At(x, z));
            for (int z = -8; z <= 8; z++) wires.Add(At(0, z));
            foreach (var building in needBridge)
            {
                int trunk = building.Position.z >= center.z ? center.z + 8 : center.z - 8;
                for (int z = Math.Min(building.Position.z, trunk); z <= Math.Max(building.Position.z, trunk); z++)
                    wires.Add(new IntVec3(building.Position.x, 0, z));
            }
            var conduit = MCW_ThingDefOf.HiddenConduit;
            foreach (var cell in wires)
                if (cell.InBounds(map) && !cell.GetThingList(map).Any(t => t.TryGetComp<CompPower>()?.Props.transmitsPower == true))
                { var wire = ThingMaker.MakeThing(conduit); wire.SetFaction(faction); GenSpawn.Spawn(wire, cell, map); }
            map.powerNetManager.UpdatePowerNetsAndConnections_First();
            foreach (var plant in equipment.Select(b => b.TryGetComp<CompPowerPlant>()).OfType<CompPowerPlant>())
                plant.UpdateDesiredPowerOutput();
        }
        if (!map.gameConditionManager.ElectricityDisabled(map))
            foreach (var consumer in equipment.Select(b => b.TryGetComp<CompPowerTrader>()).OfType<CompPowerTrader>())
                if (consumer.PowerNet?.CanPowerNow(consumer) == true) consumer.PowerOn = true;
    }
}
public class HeadquartersBuilding { public string thing = "", stuff = ""; public int x, z, rotation; }
public class HeadquartersCell { public int x,z; public string terrain = ""; public bool roof; }
