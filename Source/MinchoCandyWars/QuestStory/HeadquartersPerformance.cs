#nullable disable
using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace MinchoCandyWars.QuestStory;

/// <summary>
/// 终局总部地图 8×8 格空间威胁网格（零 GC 分配，按地图尺寸动态分配）。
/// 维护两层状态：周期扫描的敌对目标时间戳（bucketStamp）与受击/空投事件触发的瞬醒期限（wakeUntilTick）。
/// </summary>
public sealed class HqThreatGrid
{
    public const int BucketSize = 8;

    private readonly int gridW;
    private readonly int gridZ;
    private readonly int[] bucketStamp;
    private readonly int[] wakeUntilTick;
    private int currentStamp;

    public HqThreatGrid(Map map)
    {
        gridW = Math.Max(1, (map.Size.x + BucketSize - 1) / BucketSize);
        gridZ = Math.Max(1, (map.Size.z + BucketSize - 1) / BucketSize);
        int total = gridW * gridZ;
        bucketStamp = new int[total];
        wakeUntilTick = new int[total];
    }

    public bool IsInitialized => currentStamp > 0;

    public void Rebuild(Map map, Faction companyFaction, int now)
    {
        if (map == null || companyFaction == null) return;

        if (currentStamp == int.MaxValue)
        {
            Array.Clear(bucketStamp, 0, bucketStamp.Length);
            currentStamp = 1;
        }
        else
        {
            currentStamp++;
        }

        // 1. 通过原版 AttackTargetsCache 收集所有对回收公司敌对的目标（含玩家小人、机械体、动物、炮塔与同盟友军）。
        var hostileTargets = map.attackTargetsCache?.TargetsHostileToFaction(companyFaction);
        if (hostileTargets != null)
        {
            foreach (var target in hostileTargets)
            {
                var thing = target?.Thing;
                if (thing == null || !thing.Spawned || thing.Destroyed) continue;
                if (thing is Pawn p && p.Dead) continue;
                MarkCell(thing.Position);
            }
        }

        // 2. 兜底扫描玩家阵营在图活体小人（通常仅数人，防止隐形/非战斗态玩家小人未入 AttackTargetsCache）。
        var playerPawns = map.mapPawns?.SpawnedPawnsInFaction(Faction.OfPlayer);
        if (playerPawns != null)
        {
            for (int i = 0; i < playerPawns.Count; i++)
            {
                var p = playerPawns[i];
                if (p != null && p.Spawned && !p.Dead) MarkCell(p.Position);
            }
        }

        // 3. 仅在地图确实存在空投舱时，标记货舱内含玩家或对公司敌对单位的降落中/未开舱空投舱。
        var incomingPods = map.listerThings?.ThingsOfDef(ThingDefOf.DropPodIncoming);
        if (incomingPods != null && incomingPods.Count > 0)
        {
            for (int i = 0; i < incomingPods.Count; i++)
            {
                if (incomingPods[i] is not DropPodIncoming pod || !pod.Spawned || pod.Destroyed) continue;
                if (IsHostileDropPod(pod, companyFaction))
                {
                    MarkCell(pod.Position);
                    WakeArea(pod.Position, now + 120, radiusBuckets: 1);
                }
            }
        }
        var activePods = map.listerThings?.ThingsInGroup(ThingRequestGroup.ActiveTransporter);
        if (activePods != null && activePods.Count > 0)
        {
            for (int i = 0; i < activePods.Count; i++)
            {
                if (activePods[i] is not ActiveTransporter transporter || !transporter.Spawned || transporter.Destroyed) continue;
                if (IsHostileTransporter(transporter, companyFaction))
                {
                    MarkCell(transporter.Position);
                    WakeArea(transporter.Position, now + 120, radiusBuckets: 1);
                }
            }
        }
    }

    private static bool IsHostileDropPod(DropPodIncoming pod, Faction companyFaction)
    {
        if (pod.innerContainer == null || pod.innerContainer.Count == 0) return false;
        if (pod.innerContainer[0] is not ActiveTransporter transporter) return false;
        return IsHostileTransporter(transporter, companyFaction);
    }

    private static bool IsHostileTransporter(ActiveTransporter transporter, Faction companyFaction)
    {
        var contents = transporter?.Contents?.innerContainer;
        if (contents == null || contents.Count == 0) return false;

        for (int i = 0; i < contents.Count; i++)
        {
            var thing = contents[i];
            if (thing?.Faction == null) continue;
            if (thing.Faction == Faction.OfPlayer || thing.Faction.HostileTo(companyFaction))
                return true;
        }
        return false;
    }

    private void MarkCell(IntVec3 pos)
    {
        int bx = pos.x / BucketSize;
        int bz = pos.z / BucketSize;
        if ((uint)bx >= (uint)gridW || (uint)bz >= (uint)gridZ) return;
        bucketStamp[bz * gridW + bx] = currentStamp;
    }

    public void WakeArea(IntVec3 pos, int wakeUntil, int radiusBuckets = 1)
    {
        int cx = Math.Clamp(pos.x / BucketSize, 0, gridW - 1);
        int cz = Math.Clamp(pos.z / BucketSize, 0, gridZ - 1);
        int minX = Math.Max(0, cx - radiusBuckets);
        int maxX = Math.Min(gridW - 1, cx + radiusBuckets);
        int minZ = Math.Max(0, cz - radiusBuckets);
        int maxZ = Math.Min(gridZ - 1, cz + radiusBuckets);

        for (int bz = minZ; bz <= maxZ; bz++)
        {
            int row = bz * gridW;
            for (int bx = minX; bx <= maxX; bx++)
            {
                int idx = row + bx;
                if (wakeUntil > wakeUntilTick[idx]) wakeUntilTick[idx] = wakeUntil;
            }
        }
    }

    public bool HasThreatNear(IntVec3 pos, float radius, int now)
    {
        // 首次重建前保守放行，绝不在未初始化状态下休眠。
        if (currentStamp == 0) return true;

        int r = (int)Math.Ceiling(radius);
        int minX = Math.Max(0, (pos.x - r) / BucketSize);
        int maxX = Math.Min(gridW - 1, (pos.x + r) / BucketSize);
        int minZ = Math.Max(0, (pos.z - r) / BucketSize);
        int maxZ = Math.Min(gridZ - 1, (pos.z + r) / BucketSize);

        for (int bz = minZ; bz <= maxZ; bz++)
        {
            int row = bz * gridW;
            for (int bx = minX; bx <= maxX; bx++)
            {
                int idx = row + bx;
                if (bucketStamp[idx] == currentStamp || wakeUntilTick[idx] >= now)
                    return true;
            }
        }
        return false;
    }
}

/// <summary>
/// 终局总部性能优化中枢：管理活跃终局地图表（随 Current.Game 自动重置防读档残留）、
/// 战场非玩家 NPC 尸体/战斗污渍封顶清理，以及供实机基准测速使用的轻量统计计数。
/// </summary>
public static class HeadquartersPerformance
{
    public const int CorpseCap = 60;
    public const int FilthTriggerThreshold = 240;
    public const int FilthTargetAfterTrim = 140;

    private static Game trackedGame;
    private static readonly Dictionary<int, HeadquartersCombat> activeByMapId = new Dictionary<int, HeadquartersCombat>();
    private static bool hasActiveHq;

    // 轻量性能遥测计数器（供 A/B 实机测速验证）
    internal static long TurretSearchSkipped;
    internal static long TurretSearchAllowed;
    internal static long GuardIdleThrottled;
    internal static long GuardInstantWakes;
    internal static long BattleLogFiltered;
    internal static long CorpsesTrimmed;
    internal static long FilthTrimmed;

    // 复用临时排序缓冲，避免 300 tick 清理时反复分配列表
    private static readonly List<Corpse> tmpCorpseCandidates = new List<Corpse>(128);
    private static readonly List<Filth> tmpFilthCandidates = new List<Filth>(512);

    internal static void ResetCounters()
    {
        TurretSearchSkipped = 0;
        TurretSearchAllowed = 0;
        GuardIdleThrottled = 0;
        GuardInstantWakes = 0;
        BattleLogFiltered = 0;
        CorpsesTrimmed = 0;
        FilthTrimmed = 0;
    }

    private static void EnsureGameSync()
    {
        var cur = Current.Game;
        if (ReferenceEquals(trackedGame, cur)) return;
        trackedGame = cur;
        activeByMapId.Clear();
        hasActiveHq = false;
    }

    public static bool HasActiveHq
    {
        get
        {
            EnsureGameSync();
            return hasActiveHq;
        }
    }

    internal static void SyncMapRegistration(HeadquartersCombat combat, bool active)
    {
        EnsureGameSync();
        if (combat?.map == null) return;
        int id = combat.map.uniqueID;
        if (active)
        {
            activeByMapId[id] = combat;
            hasActiveHq = true;
        }
        else if (activeByMapId.Remove(id))
        {
            hasActiveHq = activeByMapId.Count > 0;
        }
    }

    internal static void UnregisterMap(Map map)
    {
        EnsureGameSync();
        if (map == null) return;
        if (activeByMapId.Remove(map.uniqueID))
            hasActiveHq = activeByMapId.Count > 0;
    }

    internal static bool TryGetActiveCombat(Map map, out HeadquartersCombat combat)
    {
        EnsureGameSync();
        if (!hasActiveHq || map == null)
        {
            combat = null;
            return false;
        }
        if (activeByMapId.TryGetValue(map.uniqueID, out combat))
        {
            if (combat != null && combat.map == map && !map.Disposed)
                return true;
            activeByMapId.Remove(map.uniqueID);
            hasActiveHq = activeByMapId.Count > 0;
        }
        combat = null;
        return false;
    }

    internal static bool IsActiveHqMap(Map map) => TryGetActiveCombat(map, out _);

    internal static bool IsPlayerProtectedPawn(Pawn pawn)
    {
        if (pawn == null) return false;
        return pawn.Faction == Faction.OfPlayer
            || pawn.IsColonist
            || pawn.IsPlayerControlled
            || pawn.IsSlaveOfColony
            || pawn.IsPrisonerOfColony;
    }

    private static bool HasExternalQuestTag(List<string> tags)
    {
        if (tags == null || tags.Count == 0) return false;
        for (int i = 0; i < tags.Count; i++)
        {
            string tag = tags[i];
            if (string.IsNullOrEmpty(tag)) continue;
            if (tag != HeadquartersCombat.FighterTag && tag != AllianceBattleOrders.FighterTag)
                return true;
        }
        return false;
    }

    private static bool IsImportantStoryPawn(Pawn pawn)
    {
        if (pawn == null) return false;
        if (pawn.Faction?.leader == pawn) return true;
        var story = Story.Current;
        if (story != null)
        {
            if (ReferenceEquals(pawn, StoryCampaign.Chief(0))
                || ReferenceEquals(pawn, StoryCampaign.Chief(1))
                || ReferenceEquals(pawn, StoryCampaign.Chief(2)))
                return true;
        }
        return false;
    }

    private static bool IsBattleFilth(ThingDef def)
    {
        if (def == null) return false;
        if (def == ThingDefOf.Filth_Blood
            || def == ThingDefOf.Filth_BloodSmear
            || def == ThingDefOf.Filth_BloodInsect
            || def == ThingDefOf.Filth_RubbleBuilding
            || def == ThingDefOf.Filth_RubbleRock
            || def == ThingDefOf.Filth_Ash
            || def == ThingDefOf.Filth_MachineBits
            || def == ThingDefOf.Filth_Fuel
            || def == ThingDefOf.Filth_CorpseBile
            || def == ThingDefOf.Filth_Slime
            || def == ThingDefOf.Filth_Dirt
            || def == ThingDefOf.Filth_Trash
            || def == ThingDefOf.Filth_BlastMark
            || def == ThingDefOf.Filth_FireFoam)
            return true;

        // 兼容薄荷/异种血迹等常规可扫除战斗污渍（排除带有非标准 Comp 的特殊地面物）。
        if (def.filth != null && def.filth.cleaningWorkToReduceThickness > 0f
            && (def.comps == null || def.comps.Count == 0)
            && def.defName != null
            && (def.defName.StartsWith("Filth_Blood", StringComparison.Ordinal)
                || def.defName.StartsWith("Mincho_Filth", StringComparison.Ordinal)))
            return true;

        return false;
    }

    /// <summary>
    /// 每 300 tick 在终局总部地图上限制非玩家 NPC 尸体数量与战区战斗污渍数量，
    /// 防止持久激战导致 TickList.Normal 与存档体积膨胀。
    /// </summary>
    internal static void TrimBattlefieldDebris(Map map)
    {
        if (map == null || map.Disposed) return;

        // 1. 非玩家 NPC 尸体封顶（仅限回收公司与同盟杂兵，严禁碰玩家、预留、搬运中、任务引用及重要角色）
        tmpCorpseCandidates.Clear();
        var corpses = map.listerThings?.ThingsInGroup(ThingRequestGroup.Corpse);
        if (corpses != null && corpses.Count > CorpseCap)
        {
            for (int i = 0; i < corpses.Count; i++)
            {
                if (corpses[i] is not Corpse corpse || !corpse.Spawned || corpse.Destroyed) continue;
                if (corpse.ParentHolder != map) continue;
                var inner = corpse.InnerPawn;
                if (inner == null) continue;
                if (IsPlayerProtectedPawn(inner)) continue;

                var fDef = inner.Faction?.def;
                if (fDef != MCW_DefOf.MCW_RecycleCorp_Faction && fDef != MCW_DefOf.MCW_Alliance_Faction) continue;
                if (map.reservationManager != null && map.reservationManager.IsReserved(corpse)) continue;
                if (HasExternalQuestTag(corpse.questTags) || HasExternalQuestTag(inner.questTags)) continue;
                if (QuestUtility.IsReservedByQuestOrQuestBeingGenerated(inner)
                    || inner.IsQuestLodger() || inner.IsQuestHelper() || inner.IsQuestReward()) continue;
                if (IsImportantStoryPawn(inner)) continue;

                tmpCorpseCandidates.Add(corpse);
            }

            int excess = tmpCorpseCandidates.Count - CorpseCap;
            if (excess > 0)
            {
                tmpCorpseCandidates.Sort(CompareOldestCorpseFirst);
                for (int i = 0; i < excess; i++)
                {
                    var victim = tmpCorpseCandidates[i];
                    if (victim != null && !victim.Destroyed && victim.Spawned)
                    {
                        // Destroy(Vanish) 会直接连带装备与衣物干净销毁，绝不爆一地垃圾破衣。
                        victim.Destroy(DestroyMode.Vanish);
                        CorpsesTrimmed++;
                    }
                }
            }
            tmpCorpseCandidates.Clear();
        }

        // 2. 终局战区战斗污渍封顶（仅限总部及外围交战圈内的常规战斗污渍，超 240 压回 140）
        tmpFilthCandidates.Clear();
        var filths = map.listerThings?.ThingsInGroup(ThingRequestGroup.Filth);
        if (filths != null && filths.Count > FilthTriggerThreshold)
        {
            int battleRadius = HeadquartersLayout.Radius + 32;
            var center = map.Center;
            for (int i = 0; i < filths.Count; i++)
            {
                if (filths[i] is not Filth filth || !filth.Spawned || filth.Destroyed) continue;
                if (!filth.Position.InHorDistOf(center, battleRadius)) continue;
                if (!IsBattleFilth(filth.def)) continue;
                tmpFilthCandidates.Add(filth);
            }

            int excessFilth = tmpFilthCandidates.Count - FilthTargetAfterTrim;
            if (tmpFilthCandidates.Count > FilthTriggerThreshold && excessFilth > 0)
            {
                tmpFilthCandidates.Sort(CompareOldestFilthFirst);
                for (int i = 0; i < excessFilth; i++)
                {
                    var filth = tmpFilthCandidates[i];
                    if (filth != null && !filth.Destroyed && filth.Spawned)
                    {
                        filth.Destroy(DestroyMode.Vanish);
                        FilthTrimmed++;
                    }
                }
            }
            tmpFilthCandidates.Clear();
        }
    }

    private static int CompareOldestCorpseFirst(Corpse a, Corpse b)
    {
        int cmp = b.Age.CompareTo(a.Age);
        if (cmp != 0) return cmp;
        float rotA = a.TryGetComp<CompRottable>()?.RotProgress ?? 0f;
        float rotB = b.TryGetComp<CompRottable>()?.RotProgress ?? 0f;
        cmp = rotB.CompareTo(rotA);
        if (cmp != 0) return cmp;
        return a.thingIDNumber.CompareTo(b.thingIDNumber);
    }

    private static int CompareOldestFilthFirst(Filth a, Filth b)
    {
        int cmp = b.TicksSinceThickened.CompareTo(a.TicksSinceThickened);
        if (cmp != 0) return cmp;
        return a.thingIDNumber.CompareTo(b.thingIDNumber);
    }
}

/// <summary>
/// 终局总部回收公司炮塔区块休眠短路：
/// 仅在激活中的终局总部地图上，当射程 + 6 格安全缓冲（叠加 8 格网格余量，实际提前 6~14 格苏醒）内无任何敌对目标且无受击/空投瞬醒信号时，
/// 跳过昂贵的 AttackTargetFinder.BestShootTargetFromCurrentPosition 全图扫描。
/// </summary>
[HarmonyPatch(typeof(Building_TurretGun), nameof(Building_TurretGun.TryFindNewTarget))]
[HarmonyPriority(Priority.Low)]
internal static class HeadquartersTurretDormancyPatch
{
    private const float RangeSafetyBuffer = 6f;

    private static bool Prefix(Building_TurretGun __instance, ref LocalTargetInfo __result)
    {
        if (!HeadquartersPerformance.HasActiveHq) return true;
        if (__instance == null || !__instance.Spawned || __instance.Destroyed) return true;
        if (__instance.Faction?.def != MCW_DefOf.MCW_RecycleCorp_Faction) return true;
        if (__instance.ForcedTarget.IsValid) return true;

        var map = __instance.Map;
        if (!HeadquartersPerformance.TryGetActiveCombat(map, out var combat)) return true;

        var verb = __instance.AttackVerb;
        if (verb?.verbProps == null || verb.ProjectileFliesOverhead()) return true;

        float range = verb.EffectiveRange;
        if (range <= 0f || range > 120f) return true;

        int now = Find.TickManager?.TicksGame ?? 0;
        if (!combat.HasThreatNear(__instance.Position, range + RangeSafetyBuffer, now))
        {
            __result = LocalTargetInfo.Invalid;
            HeadquartersPerformance.TurretSearchSkipped++;
            return false;
        }

        HeadquartersPerformance.TurretSearchAllowed++;
        return true;
    }
}

/// <summary>
/// 终局总部纯 NPC 互射高频 BattleLog 过滤：
/// 仅过滤活跃终局地图内双方皆非玩家的常规开火/命中/近战条目；
/// 100% 保留所有涉及玩家（殖民者/机械体/动物/奴隶/囚犯）的日志、全部 StateTransition 击杀/倒地日志，以及所有其他地图日志。
/// </summary>
[HarmonyPatch(typeof(BattleLog), nameof(BattleLog.Add))]
internal static class HeadquartersBattleLogFilterPatch
{
    private static bool Prefix(LogEntry entry)
    {
        if (!HeadquartersPerformance.HasActiveHq || entry == null) return true;

        if (entry is not (BattleLogEntry_RangedFire or BattleLogEntry_RangedImpact or BattleLogEntry_MeleeCombat))
            return true;

        bool hasConcern = false;
        foreach (var thing in entry.GetConcerns())
        {
            if (thing == null) return true;
            hasConcern = true;

            if (thing is Pawn pawn)
            {
                if (HeadquartersPerformance.IsPlayerProtectedPawn(pawn)) return true;
                var m = pawn.MapHeld;
                if (m == null || !HeadquartersPerformance.IsActiveHqMap(m)) return true;
            }
            else
            {
                if (thing.Faction == Faction.OfPlayer) return true;
                var m = thing.MapHeld;
                if (m == null || !HeadquartersPerformance.IsActiveHqMap(m)) return true;
            }
        }

        if (!hasConcern) return true;

        HeadquartersPerformance.BattleLogFiltered++;
        return false;
    }
}

/// <summary>
/// 终局总部受击零延迟瞬醒：
/// 当活跃终局地图上的回收公司炮塔或守卫受到任何伤害时，立刻唤醒受击点与攻击者所在区块，
/// 并中断周边站岗等待中的守卫，保证 0 延迟反击。
/// </summary>
[HarmonyPatch(typeof(Thing), nameof(Thing.PostApplyDamage))]
internal static class HeadquartersDamageWakePatch
{
    private static void Postfix(Thing __instance, DamageInfo dinfo)
    {
        if (!HeadquartersPerformance.HasActiveHq) return;
        if (__instance == null || !__instance.Spawned || __instance.Destroyed) return;
        if (__instance.Faction?.def != MCW_DefOf.MCW_RecycleCorp_Faction) return;
        if (__instance is not Pawn && __instance is not Building_Turret) return;

        var map = __instance.Map;
        if (!HeadquartersPerformance.TryGetActiveCombat(map, out var combat)) return;

        combat.NotifyCombatWake(__instance.Position, dinfo.Instigator, __instance as Pawn);
    }
}
