using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MinchoCandyWars.Review;

/// <summary>瘫痪枪的目标判定：只有「珉巧、没带糖果、活着」的目标才会被麻痹。</summary>
public static class ParalyzerRules
{
    public static bool CanParalyzePawn(Thing target)
    {
        if (target is not Pawn pawn) return false;
        if (pawn.def != MCW_ThingDefOf.Mincho_ThingDef || pawn.Dead) return false;
        // 已经拥有糖饰（糖果类型）的珉巧不会被麻痹。
        return pawn.GetComp<CompMinchoCore>()?.CurrentCandyType == null;
    }
}

/// <summary>瘫痪枪的施放动词。</summary>
public class Verb_Paralyzer : Verb_CastTargetEffect
{
    private const int HighlightRefreshSlices = 16;

    private int cachedMapId = int.MinValue;
    private int cachedCasterId = int.MinValue;
    private IntVec3 cachedOrigin = IntVec3.Invalid;
    private float cachedRange = -1f;
    private int cachedCellCount;
    private bool[]? cachedHitMask;
    private readonly List<IntVec3> cachedHighlightCells = new();
    private int refreshSlice;
    private int lastRefreshTick = int.MinValue;
    private int lastDrawFrame = int.MinValue;
    private Func<IntVec3, bool>? defaultCanHitCell;

    internal IReadOnlyList<IntVec3> CachedHighlightCells => cachedHighlightCells;

    public override bool ValidateTarget(LocalTargetInfo target, bool showMessages = true)
        => ParalyzerRules.CanParalyzePawn(target.Thing) && base.ValidateTarget(target, showMessages);

    /// <summary>蓄力结束后再判一次：期间换了糖饰或目标死亡，不该白白消耗一次充能。</summary>
    protected override bool TryCastShot()
        => ParalyzerRules.CanParalyzePawn(currentTarget.Thing) && base.TryCastShot();

    /// <summary>
    /// 覆写范围预览：保持鼠标目标实时判定，对 41.9 格范围环做实例缓存与 16 片交错增量刷新，
    /// 避免每渲染帧重复执行 5,513 次 CanHitTarget 射线检查。
    /// </summary>
    public override void DrawHighlight(LocalTargetInfo target)
    {
        if (caster == null || !caster.Spawned || caster.Map == null || caster.Map != Find.CurrentMap)
        {
            return;
        }

        if (target.IsValid && CanHitTarget(target))
        {
            GenDraw.DrawTargetHighlightWithLayer(target.CenterVector3, AltitudeLayer.MetaOverlays);
            DrawHighlightFieldRadiusAroundTarget(target);
        }

        float range = EffectiveRange;
        if (range <= 0f)
        {
            return;
        }

        if (range > GenRadial.MaxRadialPatternRadius)
        {
            GenDraw.DrawRadiusRing(caster.Position, range, Color.white);
            return;
        }

        defaultCanHitCell ??= CanHitCell;
        UpdateHighlightCache(
            caster.Map.uniqueID,
            caster.thingIDNumber,
            caster.Position,
            range,
            Find.TickManager?.TicksGame ?? 0,
            Time.frameCount,
            caster.Map,
            defaultCanHitCell);

        if (cachedHighlightCells.Count > 0)
        {
            GenDraw.DrawFieldEdges(cachedHighlightCells, Color.white);
        }
    }

    private bool CanHitCell(IntVec3 cell) => CanHitTarget(cell);

    internal void UpdateHighlightCache(
        int mapId,
        int casterId,
        IntVec3 origin,
        float range,
        int ticksGame,
        int frameCount,
        Map? map,
        Func<IntVec3, bool> canHitCell)
    {
        int cellCount = GenRadial.NumCellsInRadius(range);
        bool interrupted = lastDrawFrame == int.MinValue || frameCount < lastDrawFrame || frameCount - lastDrawFrame > 2;
        bool tickRewound = lastRefreshTick != int.MinValue && ticksGame < lastRefreshTick;
        bool needsFullRebuild = interrupted
            || tickRewound
            || cachedMapId != mapId
            || cachedCasterId != casterId
            || cachedOrigin != origin
            || !Mathf.Approximately(cachedRange, range)
            || cachedCellCount != cellCount
            || cachedHitMask == null
            || cachedHitMask.Length < cellCount;

        lastDrawFrame = frameCount;

        if (needsFullRebuild)
        {
            if (cachedHitMask == null || cachedHitMask.Length < cellCount)
            {
                cachedHitMask = new bool[cellCount];
            }

            cachedMapId = mapId;
            cachedCasterId = casterId;
            cachedOrigin = origin;
            cachedRange = range;
            cachedCellCount = cellCount;
            refreshSlice = 0;
            lastRefreshTick = ticksGame;

            cachedHighlightCells.Clear();
            for (int i = 0; i < cellCount; i++)
            {
                IntVec3 cell = origin + GenRadial.RadialPattern[i];
                bool hit = (map == null || cell.InBounds(map)) && canHitCell(cell);
                cachedHitMask[i] = hit;
                if (hit)
                {
                    cachedHighlightCells.Add(cell);
                }
            }
            return;
        }

        // 同一游戏刻内重复渲染（或暂停保持瞄准）不再重复执行逐格命中检查。
        if (ticksGame == lastRefreshTick)
        {
            return;
        }

        // 变速下每次渲染最多推进 1 片交错采样，不按 tick 差值循环追补。
        lastRefreshTick = ticksGame;
        bool changed = false;
        for (int i = refreshSlice; i < cellCount; i += HighlightRefreshSlices)
        {
            IntVec3 cell = origin + GenRadial.RadialPattern[i];
            bool hit = (map == null || cell.InBounds(map)) && canHitCell(cell);
            if (cachedHitMask![i] != hit)
            {
                cachedHitMask[i] = hit;
                changed = true;
            }
        }
        refreshSlice = (refreshSlice + 1) % HighlightRefreshSlices;

        if (changed)
        {
            cachedHighlightCells.Clear();
            for (int i = 0; i < cellCount; i++)
            {
                if (cachedHitMask![i])
                {
                    cachedHighlightCells.Add(origin + GenRadial.RadialPattern[i]);
                }
            }
        }
    }
}

/// <summary>命中效果：施加麻痹 Hediff，重复命中时刷新而非叠加。</summary>
public class ParalyzerEffect : CompTargetEffect
{
    public override bool CanApplyOn(Thing target) => ParalyzerRules.CanParalyzePawn(target);

    public override void DoEffectOn(Pawn user, Thing target)
    {
        if (!CanApplyOn(target)) return;

        var pawn = (Pawn)target;
        HediffDef def = MCW_HediffDefOf.MCW_Paralyzed047;
        Hediff existing = pawn.health.hediffSet.GetFirstHediffOfDef(def);
        if (existing != null) pawn.health.RemoveHediff(existing);
        pawn.health.AddHediff(def);
    }
}

// 只在回收队员的战斗决策中使用瘫痪器，不改变玩家手动施放和糖饰免疫规则。
[HarmonyLib.HarmonyPatch(typeof(JobGiver_AIFightEnemy), "TryGiveJob")]
static class RecycleParalyzerAI
{
    static void Postfix(Pawn pawn, ref Job __result)
    {
        if (pawn.Faction?.def != MCW_DefOf.MCW_RecycleCorp_Faction || !pawn.Spawned || pawn.Downed || !pawn.RaceProps.Humanlike) return;
        foreach (var item in pawn.apparel.WornApparel)
        {
            if (item.def != MCW_ThingDefOf.MCW_Paralyzer) continue;
            var comp = item.TryGetComp<CompApparelReloadable>();
            if (comp == null || !comp.CanBeUsed(out _)) continue;
            var verb = comp.VerbTracker.PrimaryVerb;
            Pawn? target = null;
            float nearest = float.MaxValue;
            foreach (var candidate in pawn.Map.mapPawns.AllPawnsSpawned)
            {
                if (candidate.Downed || !candidate.HostileTo(pawn) || !ParalyzerRules.CanParalyzePawn(candidate)
                    || candidate.health.hediffSet.HasHediff(MCW_HediffDefOf.MCW_Paralyzed047)) continue;
                float distance = candidate.Position.DistanceToSquared(pawn.Position);
                if (distance >= nearest || !verb.CanHitTarget(candidate)) continue;
                nearest = distance; target = candidate;
            }
            if (target == null) continue;
            __result = JobMaker.MakeJob(JobDefOf.UseVerbOnThing, target);
            __result.verbToUse = verb;
            return;
        }
    }
}
