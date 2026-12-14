using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Verse;

namespace MinchoCandyWars.Buildings
{
    public class MapComponent_CellTemperatureOverrideRegistry : MapComponent
    {
        // 单一弱引用表按 Map 索引组件，退图/新开档/切档自动随 Map GC 回收，无静态强引用泄漏与多状态同步问题。
        private static readonly ConditionalWeakTable<Map, MapComponent_CellTemperatureOverrideRegistry> Cache = new();

        public static bool HasOverridesOnMap(Map map)
        {
            return map != null && Cache.TryGetValue(map, out var comp) && comp.overridesByCell.Count > 0;
        }

        public static MapComponent_CellTemperatureOverrideRegistry Get(Map map)
        {
            if (!Cache.TryGetValue(map, out MapComponent_CellTemperatureOverrideRegistry? comp))
            {
                comp = map.GetComponent<MapComponent_CellTemperatureOverrideRegistry>();
                if (comp != null) Cache.AddOrUpdate(map, comp);
            }
            return comp!;
        }
        private readonly Dictionary<IntVec3, List<CompCellTemperatureOverride>> overridesByCell = new Dictionary<IntVec3, List<CompCellTemperatureOverride>>();

        public MapComponent_CellTemperatureOverrideRegistry(Map map) : base(map)
        {
            if (map != null) Cache.AddOrUpdate(map, this);
        }

        public override void MapRemoved()
        {
            base.MapRemoved();
            if (map != null) Cache.Remove(map);
        }

        public void Register(IntVec3 cell, CompCellTemperatureOverride comp)
        {
            if (!overridesByCell.TryGetValue(cell, out List<CompCellTemperatureOverride> list))
            {
                list = new List<CompCellTemperatureOverride>();
                overridesByCell[cell] = list;
            }

            if (!list.Contains(comp))
            {
                list.Add(comp);
            }
            if (map != null) Cache.AddOrUpdate(map, this);
        }

        public void Deregister(IntVec3 cell, CompCellTemperatureOverride comp)
        {
            if (!overridesByCell.TryGetValue(cell, out List<CompCellTemperatureOverride> list))
            {
                return;
            }

            list.Remove(comp);
            if (list.Count == 0)
            {
                overridesByCell.Remove(cell);
            }
        }

        public bool TryGetTemperatureOverride(IntVec3 cell, out float temperature)
        {
            temperature = 0f;
            if (overridesByCell.Count == 0 || !overridesByCell.TryGetValue(cell, out List<CompCellTemperatureOverride> list) || list.Count == 0)
            {
                return false;
            }

            for (int i = list.Count - 1; i >= 0; i--)
            {
                CompCellTemperatureOverride comp = list[i];
                if (comp?.parent == null || comp.parent.DestroyedOrNull() || !comp.parent.Spawned)
                {
                    list.RemoveAt(i);
                    continue;
                }

                temperature = comp.Props.temperature;
                return true;
            }

            overridesByCell.Remove(cell);
            return false;
        }
    }
}
