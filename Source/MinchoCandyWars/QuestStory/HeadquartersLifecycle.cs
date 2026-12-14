using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
namespace MinchoCandyWars.QuestStory;

public class HeadquartersLifecycle : MapComponent
{
    public bool PlayerEntered;
    private MapParent? cachedParent;
    private bool isHqCached;
    public HeadquartersLifecycle(Map map) : base(map) { }
    public bool IsHqMap
    {
        get
        {
            var parent = map.Parent;
            if (!ReferenceEquals(cachedParent, parent))
            {
                cachedParent = parent;
                isHqCached = IsHeadquarters(parent);
            }
            return isHqCached;
        }
    }
    public static bool IsHeadquarters(MapParent? parent) => parent is Site site && site.parts.Any(p => p.def == MCW_DefOf.MCW_RecycleHQ);
    public void ObservePlayer() { if (!PlayerEntered && IsHqMap && map.mapPawns.AnyPawnBlockingMapRemoval) PlayerEntered = true; }
    public override void MapComponentTick()
    {
        if (PlayerEntered || !IsHqMap) return;
        if ((Find.TickManager.TicksGame & 15) == 0) ObservePlayer();
    }
    public override void ExposeData() { base.ExposeData(); Scribe_Values.Look(ref PlayerEntered,"headquartersPlayerEntered"); }
}

/// <summary>
/// 在 order 550（重力船预留着陆区 order 600 之前）把总部中心 125×115 占地登记到 UsedRects；
/// 若本次是通过 Odyssey 重力船进场，则在外围确定性搜索不与总部重叠的安全落点并预设 PlayerStartSpot，
/// 交由原版 order 600 ReserveGravshipArea 与 order 1700 GravshipMarker 走标准清场与落地流程。
/// </summary>
public class HeadquartersReserveFootprint : GenStep
{
    internal const int HqWidth = 125;
    internal const int HqHeight = 115;
    private const int CoreProtectionSize = 35;
    private const int GravshipClearEdgeRadius = 2;
    internal const int EdgeMargin = 10;
    internal const int SafetyGap = 6;
    internal const int MaxDynamicMapSide = 450;

    public override int SeedPart => 107105;

    internal static HashSet<IntVec3> CollectGravshipFootprintCells(Gravship gravship)
    {
        var cells = GravshipPlacementUtility.GetCellsAdjacentToSubstructure(gravship.OccupiedRects, GravshipClearEdgeRadius);
        List<IntVec3>? exclusionCells = null;
        foreach (var (thing, data) in gravship.ThrusterPlacements)
        {
            var comp = thing?.def?.GetCompProperties<CompProperties_GravshipThruster>();
            if (comp == null) continue;
            comp.GetExclusionZone(data.local, data.rotation, ref exclusionCells);
            if (exclusionCells == null) continue;
            for (int i = 0; i < exclusionCells.Count; i++) cells.Add(exclusionCells[i]);
        }
        return cells;
    }

    internal static bool TryGetBounds(HashSet<IntVec3> cells, out CellRect bounds)
    {
        if (cells == null || cells.Count == 0)
        {
            bounds = CellRect.Empty;
            return false;
        }
        int minX = int.MaxValue, maxX = int.MinValue, minZ = int.MaxValue, maxZ = int.MinValue;
        foreach (var c in cells)
        {
            if (c.x < minX) minX = c.x;
            if (c.x > maxX) maxX = c.x;
            if (c.z < minZ) minZ = c.z;
            if (c.z > maxZ) maxZ = c.z;
        }
        bounds = new CellRect(minX, minZ, maxX - minX + 1, maxZ - minZ + 1);
        return true;
    }

    public override void Generate(Map map, GenStepParams parms)
    {
        var used = MapGenerator.GetOrGenerateVar<List<CellRect>>("UsedRects");
        var hqRect = CellRect.CenteredOn(map.Center, HqWidth, HqHeight).ClipInsideMap(map);
        used.Add(hqRect);

        if (!ModsConfig.OdysseyActive || parms.gravship == null || MapGenerator.PlayerStartSpotValid) return;
        var shipCellSet = CollectGravshipFootprintCells(parms.gravship);
        if (!TryGetBounds(shipCellSet, out var localBounds)) return;

        int edge = (map.IsPocketMap || (map.Tile.Valid && map.Tile.LayerDef?.ignoreNoBuildArea == true)) ? 0 : EdgeMargin;
        int minCx = edge - localBounds.minX;
        int maxCx = map.Size.x - 1 - edge - localBounds.maxX;
        int minCz = edge - localBounds.minZ;
        int maxCz = map.Size.z - 1 - edge - localBounds.maxZ;
        if (minCx > maxCx || minCz > maxCz) return;

        var shipCells = new IntVec3[shipCellSet.Count];
        shipCellSet.CopyTo(shipCells);
        var preferred = new IntVec3(map.Center.x, 0, Math.Max(minCz, hqRect.minZ - 12));

        // 第一轮：粗步长扫描外围与总部包围盒完全分离的安全落点。
        IntVec3 bestCenter = IntVec3.Invalid;
        int bestScore = int.MaxValue;
        int bestDistSq = int.MaxValue;
        SearchGrid(map, shipCells, localBounds, minCx, maxCx, minCz, maxCz, stride: 4,
            hardBlock: hqRect, softPenaltyRect: CellRect.Empty, skipByBounds: true, preferred,
            ref bestCenter, ref bestScore, ref bestDistSq);

        // 第二轮：在粗扫最优点附近做单格精调，优先贴近零惩罚平地。
        if (bestCenter.IsValid && bestScore > 0)
        {
            int rMinX = Math.Max(minCx, bestCenter.x - 3);
            int rMaxX = Math.Min(maxCx, bestCenter.x + 3);
            int rMinZ = Math.Max(minCz, bestCenter.z - 3);
            int rMaxZ = Math.Min(maxCz, bestCenter.z + 3);
            SearchGrid(map, shipCells, localBounds, rMinX, rMaxX, rMinZ, rMaxZ, stride: 1,
                hardBlock: hqRect, softPenaltyRect: CellRect.Empty, skipByBounds: true, preferred,
                ref bestCenter, ref bestScore, ref bestDistSq);
        }

        // 第三轮（凹形船体兜底）：放宽包围盒剪枝，先步长 2、仍无解时再步长 1，严格禁止任何船体/排斥格落入总部。
        if (!bestCenter.IsValid)
        {
            SearchGrid(map, shipCells, localBounds, minCx, maxCx, minCz, maxCz, stride: 2,
                hardBlock: hqRect, softPenaltyRect: CellRect.Empty, skipByBounds: false, preferred,
                ref bestCenter, ref bestScore, ref bestDistSq);
        }
        if (!bestCenter.IsValid)
        {
            SearchGrid(map, shipCells, localBounds, minCx, maxCx, minCz, maxCz, stride: 1,
                hardBlock: hqRect, softPenaltyRect: CellRect.Empty, skipByBounds: false, preferred,
                ref bestCenter, ref bestScore, ref bestDistSq);
        }

        // 第四轮（极端被第三方 Mod 强行缩图时的兜底）：硬保护中心 35×35 核心电脑室，外围按重罚尽量避开。
        var coreRect = CellRect.CenteredOn(map.Center, CoreProtectionSize, CoreProtectionSize).ClipInsideMap(map);
        if (!bestCenter.IsValid)
        {
            SearchGrid(map, shipCells, localBounds, minCx, maxCx, minCz, maxCz, stride: 4,
                hardBlock: coreRect, softPenaltyRect: hqRect, skipByBounds: false, preferred,
                ref bestCenter, ref bestScore, ref bestDistSq);
            if (!bestCenter.IsValid)
            {
                SearchGrid(map, shipCells, localBounds, minCx, maxCx, minCz, maxCz, stride: 1,
                    hardBlock: coreRect, softPenaltyRect: hqRect, skipByBounds: false, preferred,
                    ref bestCenter, ref bestScore, ref bestDistSq);
            }
            else if (bestScore > 0)
            {
                int rMinX = Math.Max(minCx, bestCenter.x - 3);
                int rMaxX = Math.Min(maxCx, bestCenter.x + 3);
                int rMinZ = Math.Max(minCz, bestCenter.z - 3);
                int rMaxZ = Math.Min(maxCz, bestCenter.z + 3);
                SearchGrid(map, shipCells, localBounds, rMinX, rMaxX, rMinZ, rMaxZ, stride: 1,
                    hardBlock: coreRect, softPenaltyRect: hqRect, skipByBounds: false, preferred,
                    ref bestCenter, ref bestScore, ref bestDistSq);
            }
        }

        // 第五轮（完全无解时的最后保底）：避免 PlayerStartSpot 悬空交给原版随机砸中心，改为最小化核心电脑室重叠格数。
        if (!bestCenter.IsValid)
        {
            SearchGrid(map, shipCells, localBounds, minCx, maxCx, minCz, maxCz, stride: 4,
                hardBlock: CellRect.Empty, softPenaltyRect: coreRect, skipByBounds: false, preferred,
                ref bestCenter, ref bestScore, ref bestDistSq);
        }

        if (bestCenter.IsValid)
            MapGenerator.PlayerStartSpot = bestCenter;
    }

    private static void SearchGrid(Map map, IntVec3[] shipCells, CellRect localBounds,
        int minCx, int maxCx, int minCz, int maxCz, int stride,
        CellRect hardBlock, CellRect softPenaltyRect, bool skipByBounds, IntVec3 preferred,
        ref IntVec3 bestCenter, ref int bestScore, ref int bestDistSq)
    {
        bool hasHardBlock = !hardBlock.IsEmpty;
        for (int z = minCz; z <= maxCz; z += stride)
        {
            for (int x = minCx; x <= maxCx; x += stride)
            {
                var cand = new IntVec3(x, 0, z);
                if (skipByBounds && hasHardBlock && localBounds.MovedBy(cand).Overlaps(hardBlock)) continue;
                int distSq = cand.DistanceToSquared(preferred);
                // 已有零代价落点且当前候选距目标入口更远或相等，直接跳过避免整船遍历尖峰。
                if (bestScore == 0 && distSq >= bestDistSq) continue;
                int score = ScoreLandingCenter(cand, shipCells, map, hardBlock, softPenaltyRect, bestScore);
                if (score == int.MaxValue) continue;
                if (score < bestScore || (score == bestScore && distSq < bestDistSq))
                {
                    bestScore = score;
                    bestDistSq = distSq;
                    bestCenter = cand;
                }
            }
        }
    }

    private static int ScoreLandingCenter(IntVec3 center, IntVec3[] shipCells, Map map,
        CellRect hardBlock, CellRect softPenaltyRect, int currentBestScore)
    {
        var blockers = map.landingBlockers;
        bool hasHardBlock = !hardBlock.IsEmpty;
        bool hasSoftPenalty = !softPenaltyRect.IsEmpty;
        int spaceCount = 0;
        long totalCost = 0;
        for (int i = 0; i < shipCells.Length; i++)
        {
            var cell = center + shipCells[i];
            if (!cell.InBounds(map) || cell.InNoBuildEdgeArea(map) || (hasHardBlock && hardBlock.Contains(cell)))
                return int.MaxValue;
            if (blockers != null)
            {
                for (int b = 0; b < blockers.Count; b++)
                    if (blockers[b].Contains(cell)) return int.MaxValue;
            }
            if (hasSoftPenalty && softPenaltyRect.Contains(cell))
                totalCost += 100000;
            if (cell.GetRoof(map) != null)
                totalCost += 20;
            if (cell.Fogged(map))
                totalCost += 20;
            var edifice = cell.GetEdifice(map);
            if (edifice != null)
            {
                totalCost += edifice.def.building.isNaturalRock ? 80 : 40;
            }
            else
            {
                var terrain = cell.GetTerrain(map);
                if (terrain == TerrainDefOf.Space)
                {
                    spaceCount++;
                    totalCost += 5;
                }
                else if (terrain.passability == Traversability.Impassable)
                {
                    totalCost += 200;
                }
                else if (terrain.dangerous)
                {
                    totalCost += 80;
                }
                else if (terrain.IsWater)
                {
                    totalCost += 60;
                }
                else
                {
                    var affordances = cell.GetAffordances(map);
                    if (!affordances.Contains(TerrainAffordanceDefOf.Heavy)
                        && !affordances.Contains(TerrainAffordanceDefOf.Medium)
                        && !affordances.Contains(TerrainAffordanceDefOf.Light))
                        totalCost += 30;
                }
            }
            // 早剪枝：当前累加代价已严格差于已知最优解时立即放弃。
            if (totalCost > currentBestScore) return int.MaxValue;
        }
        if (spaceCount == shipCells.Length) totalCost += 10000;
        else if ((float)spaceCount / shipCells.Length > 0.9f) totalCost += 1000;
        return totalCost >= int.MaxValue ? int.MaxValue - 1 : (int)totalCost;
    }
}

/// <summary>
/// 仅在 Odyssey 重力船降落回收部队总部时，按实际船体与推进器排斥区尺寸按需扩图，
/// 优先仅扩展单轴最小增量，确保总部外围必然留出不重叠的安全着陆带；普通进场保持 200×200 不变。
/// </summary>
[HarmonyPatch(typeof(MapGenerator), nameof(MapGenerator.GenerateMap))]
static class HeadquartersGravshipMapSize
{
    static void Prefix(ref IntVec3 mapSize, MapParent? parent, IEnumerable<GenStepWithParams>? extraGenStepDefs)
    {
        if (!ModsConfig.OdysseyActive || !HeadquartersLifecycle.IsHeadquarters(parent) || extraGenStepDefs == null)
            return;
        Gravship? gravship = null;
        foreach (var step in extraGenStepDefs)
        {
            if (step.parms.gravship != null)
            {
                gravship = step.parms.gravship;
                break;
            }
        }
        if (gravship == null) return;

        var shipCells = HeadquartersReserveFootprint.CollectGravshipFootprintCells(gravship);
        if (!HeadquartersReserveFootprint.TryGetBounds(shipCells, out var shipBounds)) return;

        int shipW = shipBounds.Width;
        int shipH = shipBounds.Height;
        int pad = HeadquartersReserveFootprint.EdgeMargin + HeadquartersReserveFootprint.SafetyGap;
        int nsX = Math.Max(mapSize.x, shipW + 2 * pad);
        int nsZ = Math.Max(mapSize.z, HeadquartersReserveFootprint.HqHeight + 2 * (pad + shipH) + 2);
        int ewX = Math.Max(mapSize.x, HeadquartersReserveFootprint.HqWidth + 2 * (pad + shipW) + 2);
        int ewZ = Math.Max(mapSize.z, shipH + 2 * pad);

        if ((mapSize.x >= nsX && mapSize.z >= nsZ) || (mapSize.x >= ewX && mapSize.z >= ewZ))
            return;

        int maxSide = HeadquartersReserveFootprint.MaxDynamicMapSide;
        bool nsFitsCap = nsX <= maxSide && nsZ <= maxSide;
        bool ewFitsCap = ewX <= maxSide && ewZ <= maxSide;

        bool chooseNs;
        if (nsFitsCap && !ewFitsCap)
        {
            chooseNs = true;
        }
        else if (ewFitsCap && !nsFitsCap)
        {
            chooseNs = false;
        }
        else if (nsFitsCap)
        {
            chooseNs = (long)nsX * nsZ <= (long)ewX * ewZ;
        }
        else
        {
            // 两个方向均超过上限时，选超限缺口更小的方向，尽量保留最大可用着陆带。
            int nsOverflow = Math.Max(0, nsX - maxSide) + Math.Max(0, nsZ - maxSide);
            int ewOverflow = Math.Max(0, ewX - maxSide) + Math.Max(0, ewZ - maxSide);
            chooseNs = nsOverflow <= ewOverflow;
        }

        int targetX = chooseNs ? nsX : ewX;
        int targetZ = chooseNs ? nsZ : ewZ;
        mapSize = new IntVec3(
            Math.Max(mapSize.x, Math.Min(maxSide, targetX)),
            mapSize.y,
            Math.Max(mapSize.z, Math.Min(maxSide, targetZ)));
    }
}

[HarmonyPatch(typeof(MapParent), nameof(MapParent.MapGeneratorDef), MethodType.Getter)]
static class HeadquartersMapGenerator
{
    static void Postfix(MapParent __instance, ref MapGeneratorDef __result)
    {
        if (!HeadquartersLifecycle.IsHeadquarters(__instance)) return;
        var clean = DefDatabase<MapGeneratorDef>.GetNamedSilentFail("MCW_RecycleHQ_MapGenerator");
        if (clean != null) __result = clean;
    }
}
[HarmonyPatch(typeof(Site), nameof(Site.ShouldRemoveMapNow))]
static class HeadquartersDeparture
{
    static bool Prefix(Site __instance, ref bool __result, ref bool __0)
    {
        if (!HeadquartersLifecycle.IsHeadquarters(__instance) || __instance.Map == null) return true;
        var map = __instance.Map;
        var lifecycle = map.GetComponent<HeadquartersLifecycle>();
        lifecycle.ObservePlayer();
        if (!lifecycle.PlayerEntered) return true;
        // Use the native blocker check: colonists, player mechs and held/transported pawns must be safe.
        __result = !map.mapPawns.AnyPawnBlockingMapRemoval;
        __0 = __result;
        return false;
    }
}
