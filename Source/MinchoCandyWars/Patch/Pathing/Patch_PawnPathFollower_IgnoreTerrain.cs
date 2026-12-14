using System.Collections.Generic;
using HarmonyLib;
using MinchoCandyWars.Buff;
using Verse;
using Verse.AI;

namespace MinchoCandyWars.Patch.Pathing
{
    /// <summary>
    /// 核心5「无视地形减速」：对持有 MCW_PrismTerrainIgnore 的珉巧，把地形路径开销归零。
    /// GetPawnCellBaseCostOverride 返回 0 时，PathGrid 会跳过 terrainDef.pathCost，但不可通行地形仍返回 10000。
    /// </summary>
    [HarmonyPatch(typeof(Pawn_PathFollower), nameof(Pawn_PathFollower.GetPawnCellBaseCostOverride))]
    internal static class Patch_PawnPathFollower_IgnoreTerrain
    {
        private static HashSet<ThingDef>? candyBuffRaces;
        private static int cachedDefCount = -1;

        private static bool CanHoldPrismIgnore(ThingDef? raceDef)
        {
            if (raceDef == null) return false;
            var all = DefDatabase<ThingDef>.AllDefsListForReading;
            if (candyBuffRaces == null || cachedDefCount != all.Count)
            {
                var set = new HashSet<ThingDef>();
                for (int i = 0; i < all.Count; i++)
                {
                    var comps = all[i].comps;
                    if (comps == null) continue;
                    for (int j = 0; j < comps.Count; j++)
                    {
                        if (typeof(CompMinchoCandyBuffApply).IsAssignableFrom(comps[j].compClass))
                        {
                            set.Add(all[i]);
                            break;
                        }
                    }
                }
                candyBuffRaces = set;
                cachedDefCount = all.Count;
            }
            return candyBuffRaces.Contains(raceDef);
        }

        public static bool Prefix(Pawn pawn, IntVec3 c, ref int? __result)
        {
            // 按种族是否具备糖果核心组件过滤（不依赖派系），O(1) 跳过全部原版人类、机械体与动物寻路。
            if (pawn == null || !CanHoldPrismIgnore(pawn.def))
                return true;

            if (pawn.health?.hediffSet?.HasHediff(MCW_HediffDefOf.MCW_PrismTerrainIgnore) == true)
            {
                __result = 0;
                return false;
            }
            return true;
        }
    }
}
