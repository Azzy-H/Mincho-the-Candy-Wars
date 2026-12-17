#nullable disable
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;
namespace MinchoCandyWars.QuestStory;

public class LordJob_CompanyLastStand : LordJob_AssaultColony
{
    public LordJob_CompanyLastStand() { }
    public LordJob_CompanyLastStand(Faction faction) : base(faction, canKidnap: false, canTimeoutOrFlee: false,
        sappers: false, useAvoidGridSmart: false, canSteal: false, breachers: false, canPickUpOpportunisticWeapons: false) { }
    public override bool AddFleeToil => false; // Lord.SetJob otherwise injects its own casualty retreat transitions.
    public override StateGraph CreateGraph()
    {
        // The vanilla assault graph can still panic after major casualties. No retreat,
        // kidnapping or looting transitions exist here; victory explicitly assigns ExitMap.
        var graph = new StateGraph();
        graph.AddToil(new LordToil_AssaultColony());
        return graph;
    }

}
public class LordJob_CompanyGuard : LordJob_DefendPoint
{
    public IntVec3 Post;
    public LordJob_CompanyGuard() { }
    public LordJob_CompanyGuard(IntVec3 post) : base(post, wanderRadius: 5, defendRadius: 12, addFleeToil: false) { Post = post; }
    public override bool AddFleeToil => false;
    public override void ExposeData() { base.ExposeData(); Scribe_Values.Look(ref Post, "companyGuardPost"); }
}
public class PendingCompanyDropBatch : IExposable
{
    public IntVec3 Anchor = IntVec3.Invalid;
    public int Remaining;
    public int NextIndex;
    public int Attempts;

    // 仅内存暂存与重试退避，绝不序列化；Remaining 仅在成功发射空投舱后递减，保证保存读档绝不少兵。
    public readonly List<Pawn> StagedPawns = new List<Pawn>(4);
    public int NextRetryTick;

    public PendingCompanyDropBatch() { }
    public PendingCompanyDropBatch(IntVec3 anchor, int count)
    {
        Anchor = anchor;
        Remaining = count;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref Anchor, "anchor", IntVec3.Invalid);
        Scribe_Values.Look(ref Remaining, "remaining", 0);
        Scribe_Values.Look(ref NextIndex, "nextIndex", 0);
        Scribe_Values.Look(ref Attempts, "attempts", 0);
    }
}

public class PendingAllianceWave : IExposable
{
    public string RegularKind;
    public int RegularRemaining;
    public string SpecialKind;
    public int SpecialRemaining;
    public IntVec3 EntryOrigin = IntVec3.Invalid;
    public int SpawnIndex;
    public int Attempts;

    // 运行时缓存入口格与失败退避，读档后若为空则自动按 EntryOrigin 重算。
    public List<IntVec3> CachedEntries;
    public int NextRetryTick;

    public PendingAllianceWave() { }
    public PendingAllianceWave(string regularKind, int regularCount, string specialKind, int specialCount, IntVec3 entryOrigin, List<IntVec3> entries)
    {
        RegularKind = regularKind;
        RegularRemaining = regularCount;
        SpecialKind = specialKind;
        SpecialRemaining = specialCount;
        EntryOrigin = entryOrigin;
        CachedEntries = entries;
    }

    public bool IsFinished => RegularRemaining <= 0 && SpecialRemaining <= 0;

    public void ExposeData()
    {
        Scribe_Values.Look(ref RegularKind, "regularKind");
        Scribe_Values.Look(ref RegularRemaining, "regularRemaining", 0);
        Scribe_Values.Look(ref SpecialKind, "specialKind");
        Scribe_Values.Look(ref SpecialRemaining, "specialRemaining", 0);
        Scribe_Values.Look(ref EntryOrigin, "entryOrigin", IntVec3.Invalid);
        Scribe_Values.Look(ref SpawnIndex, "spawnIndex", 0);
        Scribe_Values.Look(ref Attempts, "attempts", 0);
    }
}

public class HeadquartersCombat : MapComponent
{
    public const string FighterTag = "MCW_FinaleFighter";
    // 滞回带设计（44 格休眠 / 36 格唤醒），彻底杜绝交火边界反复休眠-唤醒抖动。
    private const int GuardDormancyRadius = 44;
    private const int GuardInstantWakeRadius = 36;
    private const int GuardSentryWaitTicks = 240;
    private const int RetryBackoffTicks = 60;

    public int StartedAt = -1, NextHomeRaid = -1, NextHeadquartersDrop = -1;
    private static readonly IntVec3[] GuardPostOffsets =
    {
        new IntVec3(-24,0,-24), new IntVec3(-24,0,24), new IntVec3(24,0,-24),
        new IntVec3(24,0,24), new IntVec3(-12,0,0), new IntVec3(12,0,0), IntVec3.Zero
    };
    private RimWorld.Planet.MapParent cachedParent;
    private bool isHqCached;
    private HeadquartersLifecycle cachedLifecycle;
    private List<Pawn> pendingOrderPawns = new List<Pawn>();
    private HashSet<Pawn> pendingOrderSet = new HashSet<Pawn>();
    private List<Pawn> workingOrderPawns = new List<Pawn>();
    private List<Pawn> pendingDownedRetreats = new List<Pawn>();
    private List<PendingCompanyDropBatch> pendingCompanyDrops = new List<PendingCompanyDropBatch>();
    private List<PendingAllianceWave> pendingAllianceWaves = new List<PendingAllianceWave>();
    private readonly HashSet<Pawn> sentryIdleGuards = new HashSet<Pawn>();
    private readonly List<Pawn> workingSentryGuards = new List<Pawn>();
    private HqThreatGrid threatGrid;
    private bool postVictoryRetreatSynced;
    private bool IsHqMap
    {
        get
        {
            var parent = map.Parent;
            if (!ReferenceEquals(cachedParent, parent))
            {
                cachedParent = parent;
                isHqCached = HeadquartersLifecycle.IsHeadquarters(parent);
            }
            return isHqCached;
        }
    }
    private HeadquartersLifecycle Lifecycle => cachedLifecycle ??= map.GetComponent<HeadquartersLifecycle>();
    public HeadquartersCombat(Map map) : base(map) { }
    private MissionObjective cachedObjective;
    private MissionObjective Objective
    {
        get
        {
            if (cachedObjective == null || cachedObjective.Site != map.Parent || cachedObjective.quest.State != QuestState.Ongoing)
                cachedObjective = MissionObjective.For(map);
            return cachedObjective;
        }
    }
    public static bool IsActive(Map map)
    {
        var combat = map.GetComponent<HeadquartersCombat>();
        return combat != null && combat.IsHqMap && !Story.Current.Victory && combat.Objective is { ComputerKilled: false };
    }
    public static bool IsFighter(Pawn pawn) => pawn?.Faction?.def == MCW_DefOf.MCW_RecycleCorp_Faction
        && !pawn.Faction.defeated && !Story.Current.Victory && !pawn.IsPrisoner
        && (pawn.questTags?.Contains(FighterTag) == true || pawn.Map != null && IsActive(pawn.Map));
    public override void FinalizeInit()
    {
        base.FinalizeInit();
        bool active = IsHqMap && !Story.Current.Victory && Objective is { ComputerKilled: false };
        HeadquartersPerformance.SyncMapRegistration(this, active);
        if (active)
        {
            threatGrid ??= new HqThreatGrid(map);
            var company = Find.FactionManager?.FirstFactionOfDef(MCW_DefOf.MCW_RecycleCorp_Faction);
            if (company != null) threatGrid.Rebuild(map, company, Find.TickManager?.TicksGame ?? 0);
        }
    }
    public override void ExposeData()
    {
        base.ExposeData(); Scribe_Values.Look(ref StartedAt,"companyAttackStarted",-1);
        Scribe_Values.Look(ref NextHomeRaid,"companyNextHomeRaid",-1);
        Scribe_Values.Look(ref NextHeadquartersDrop,"companyNextHeadquartersDrop",-1);
        Scribe_Collections.Look(ref pendingCompanyDrops, "pendingCompanyDrops", LookMode.Deep);
        Scribe_Collections.Look(ref pendingAllianceWaves, "pendingAllianceWaves", LookMode.Deep);
        pendingCompanyDrops ??= new List<PendingCompanyDropBatch>();
        pendingAllianceWaves ??= new List<PendingAllianceWave>();
    }
    public override void MapRemoved()
    {
        base.MapRemoved();
        AbortPendingReinforcements();
        sentryIdleGuards.Clear();
        workingSentryGuards.Clear();
        HeadquartersPerformance.UnregisterMap(map);
        pendingOrderPawns.Clear();
        pendingOrderSet.Clear();
        workingOrderPawns.Clear();
        pendingDownedRetreats.Clear();
        postVictoryRetreatSynced = false;
    }
    internal void OnVictory()
    {
        AbortPendingReinforcements();
        WakeAllSentryGuards();
        HeadquartersPerformance.UnregisterMap(map);
        MarkPostVictorySynced();
    }
    internal static void AbortPendingPawn(Pawn pawn)
    {
        if (pawn == null) return;
        try
        {
            if (pawn.Spawned) pawn.DeSpawn(DestroyMode.Vanish);
            if (!pawn.Destroyed) pawn.Destroy(DestroyMode.Vanish);
        }
        catch (Exception ex)
        {
            Log.Warning($"[MCW] AbortPendingPawn destroy warning: {ex.Message}");
        }
        finally
        {
            try
            {
                if (Find.WorldPawns != null && Find.WorldPawns.Contains(pawn))
                    Find.WorldPawns.RemovePawn(pawn);
            }
            catch (Exception wpEx)
            {
                Log.Warning($"[MCW] AbortPendingPawn WorldPawns cleanup warning: {wpEx.Message}");
            }
        }
    }
    internal void AbortPendingReinforcements()
    {
        if (pendingCompanyDrops != null)
        {
            for (int i = 0; i < pendingCompanyDrops.Count; i++)
            {
                var staged = pendingCompanyDrops[i]?.StagedPawns;
                if (staged == null) continue;
                for (int j = 0; j < staged.Count; j++) AbortPendingPawn(staged[j]);
                staged.Clear();
            }
            pendingCompanyDrops.Clear();
        }
        pendingAllianceWaves?.Clear();
    }
    internal bool HasThreatNear(IntVec3 pos, float radius, int now)
    {
        if (threatGrid == null) return true;
        return threatGrid.HasThreatNear(pos, radius, now);
    }
    internal void NotifyCombatWake(IntVec3 pos, Thing instigator = null, Pawn damagedPawn = null)
    {
        int now = Find.TickManager?.TicksGame ?? 0;
        threatGrid ??= new HqThreatGrid(map);
        threatGrid.WakeArea(pos, now + 120, radiusBuckets: 1);
        bool hasInstigatorPos = instigator != null && instigator.Spawned && instigator.Map == map;
        IntVec3 instigatorPos = hasInstigatorPos ? instigator.Position : IntVec3.Invalid;
        if (hasInstigatorPos)
            threatGrid.WakeArea(instigatorPos, now + 120, radiusBuckets: 1);

        if (damagedPawn != null && sentryIdleGuards.Contains(damagedPawn))
            WakeSentryGuard(damagedPawn, countInstantWake: true);

        if (sentryIdleGuards.Count == 0) return;
        workingSentryGuards.Clear();
        foreach (var guard in sentryIdleGuards)
        {
            if (guard == null || !guard.Spawned || guard.Map != map || guard.Dead || guard.Downed
                || guard.CurJobDef != JobDefOf.Wait_Wander
                || guard.Position.InHorDistOf(pos, GuardInstantWakeRadius)
                || (hasInstigatorPos && guard.Position.InHorDistOf(instigatorPos, GuardInstantWakeRadius)))
            {
                workingSentryGuards.Add(guard);
            }
        }
        for (int i = 0; i < workingSentryGuards.Count; i++)
            WakeSentryGuard(workingSentryGuards[i], countInstantWake: true);
        workingSentryGuards.Clear();
    }
    private void WakeSentryGuard(Pawn guard, bool countInstantWake)
    {
        if (guard == null) return;
        bool wasTracked = sentryIdleGuards.Remove(guard);
        if (!wasTracked) return;
        if (guard.Spawned && guard.Map == map && !guard.Dead && !guard.Downed && guard.CurJobDef == JobDefOf.Wait_Wander)
        {
            guard.jobs?.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
            if (countInstantWake) HeadquartersPerformance.GuardInstantWakes++;
        }
    }
    private void WakeAllSentryGuards()
    {
        if (sentryIdleGuards.Count == 0) return;
        workingSentryGuards.Clear();
        workingSentryGuards.AddRange(sentryIdleGuards);
        sentryIdleGuards.Clear();
        for (int i = 0; i < workingSentryGuards.Count; i++)
        {
            var guard = workingSentryGuards[i];
            if (guard != null && guard.Spawned && guard.Map == map && !guard.Dead && !guard.Downed && guard.CurJobDef == JobDefOf.Wait_Wander)
                guard.jobs?.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
        }
        workingSentryGuards.Clear();
    }
    private void UpdateSentryGuardStates(Faction companyFaction, int now)
    {
        if (threatGrid == null || companyFaction == null) return;

        // 1. 检查已延长发呆等待的远端守卫：一旦 36 格内出现敌情，立刻中断等待恢复常规决策。
        if (sentryIdleGuards.Count > 0)
        {
            workingSentryGuards.Clear();
            foreach (var guard in sentryIdleGuards)
            {
                if (guard == null || !guard.Spawned || guard.Map != map || guard.Dead || guard.Downed
                    || guard.CurJobDef != JobDefOf.Wait_Wander)
                {
                    workingSentryGuards.Add(guard);
                    continue;
                }
                if (guard.mindState?.enemyTarget != null
                    || threatGrid.HasThreatNear(guard.Position, GuardInstantWakeRadius, now))
                {
                    workingSentryGuards.Add(guard);
                }
            }
            for (int i = 0; i < workingSentryGuards.Count; i++)
            {
                var g = workingSentryGuards[i];
                bool needInterrupt = g != null && g.Spawned && g.Map == map && !g.Dead && !g.Downed
                    && g.CurJobDef == JobDefOf.Wait_Wander;
                WakeSentryGuard(g, countInstantWake: needInterrupt);
            }
            workingSentryGuards.Clear();
        }

        // 2. 零打断轻柔节流：仅对已在防区岗亭内、44 格内无敌情、且自然进入 Wait_Wander 的守卫拉长其 expiryInterval，
        //    避免无意义频繁发起 GotoWander 寻路，同时零 Job 分配、零强制打断抖动。
        var guards = map.mapPawns?.SpawnedPawnsInFaction(companyFaction);
        if (guards == null || guards.Count == 0) return;
        for (int i = 0; i < guards.Count; i++)
        {
            var p = guards[i];
            if (p == null || !p.Spawned || p.Dead || p.Downed || p.Drafted || p.IsPrisoner) continue;
            if (p.mindState?.enemyTarget != null || sentryIdleGuards.Contains(p)) continue;

            var curJob = p.CurJob;
            if (curJob == null || curJob.def != JobDefOf.Wait_Wander) continue;
            if (p.GetLord()?.LordJob is not LordJob_CompanyGuard guardJob) continue;
            if (!p.Position.InHorDistOf(guardJob.Post, 12f)) continue;
            if (threatGrid.HasThreatNear(p.Position, GuardDormancyRadius, now)) continue;

            if (curJob.expiryInterval < GuardSentryWaitTicks)
                curJob.expiryInterval = GuardSentryWaitTicks;
            curJob.checkOverrideOnExpire = true;
            sentryIdleGuards.Add(p);
            HeadquartersPerformance.GuardIdleThrottled++;
        }
    }
    internal void EnqueueHeadquartersDropWave()
    {
        foreach (var direction in GenAdj.CardinalDirections)
        {
            var anchor = map.Center + direction * (HeadquartersLayout.Radius + 7);
            pendingCompanyDrops.Add(new PendingCompanyDropBatch(anchor, 4));
        }
    }
    internal void EnqueueAllianceWave(string regularKind, int regularCount, string specialKind, int specialCount, IntVec3 entryOrigin, List<IntVec3> entries)
    {
        if (regularCount <= 0 && specialCount <= 0) return;
        pendingAllianceWaves.Add(new PendingAllianceWave(regularKind, regularCount, specialKind, specialCount, entryOrigin, entries));
    }
    private void StepPendingCompanyDrops(Faction defenders)
    {
        if (pendingCompanyDrops.Count == 0) return;
        if (defenders == null || defenders.defeated || Story.Current.Victory)
        {
            AbortPendingReinforcements();
            return;
        }

        var memberKind = DefDatabase<PawnKindDef>.GetNamedSilentFail("MCW_RecycleCorp_Member");
        var leaderKind = DefDatabase<PawnKindDef>.GetNamedSilentFail("MCW_RecycleCorp_Leader");
        if (memberKind == null && leaderKind == null)
        {
            AbortPendingReinforcements();
            return;
        }

        var batch = pendingCompanyDrops[0];
        if (batch == null || batch.Remaining <= 0)
        {
            if (batch != null)
            {
                for (int j = 0; j < batch.StagedPawns.Count; j++) AbortPendingPawn(batch.StagedPawns[j]);
                batch.StagedPawns.Clear();
            }
            pendingCompanyDrops.RemoveAt(0);
            return;
        }

        int now = Find.TickManager?.TicksGame ?? 0;
        if (now < batch.NextRetryTick) return;

        // 清理暂存列表中异常失效的对象
        for (int j = batch.StagedPawns.Count - 1; j >= 0; j--)
        {
            if (batch.StagedPawns[j] == null || batch.StagedPawns[j].Destroyed)
                batch.StagedPawns.RemoveAt(j);
        }

        int podTarget = Math.Min(4, batch.Remaining);
        if (batch.StagedPawns.Count < podTarget)
        {
            int seqIndex = batch.NextIndex + batch.StagedPawns.Count;
            var kind = (seqIndex % 4 == 3 ? leaderKind : memberKind) ?? memberKind ?? leaderKind;
            var pawn = MissionBuildings.SafeGeneratePawn(new PawnGenerationRequest(kind, defenders, forceGenerateNewPawn: true, canGeneratePawnRelations: false));
            if (pawn != null)
            {
                pawn.questTags ??= new List<string>();
                pawn.questTags.Add(FighterTag);
                batch.StagedPawns.Add(pawn);
                batch.Attempts = 0;
            }
            else
            {
                batch.Attempts++;
                batch.NextRetryTick = now + RetryBackoffTicks;
                if (batch.Attempts == 1 || batch.Attempts % 10 == 0)
                    Log.Warning($"[MCW] Staggered HQ pawn generation returned null (attempt {batch.Attempts}); retrying in {RetryBackoffTicks} ticks without reducing wave size.");
                return;
            }
        }

        // 尚未凑满一舱则下个偶数 tick 继续生成，单 tick 始终最多生成 1 名小人。
        if (batch.StagedPawns.Count < podTarget) return;

        if (!TryFindDropCellNear(map, batch.Anchor, out var cell))
        {
            batch.Attempts++;
            batch.NextRetryTick = now + RetryBackoffTicks;
            if (batch.Attempts == 1 || batch.Attempts % 10 == 0)
                Log.Warning($"[MCW] No valid drop cell near {batch.Anchor} (attempt {batch.Attempts}); retrying in {RetryBackoffTicks} ticks without reducing wave size.");
            return;
        }

        var podThings = new List<Thing>(batch.StagedPawns.Count);
        for (int j = 0; j < batch.StagedPawns.Count; j++) podThings.Add(batch.StagedPawns[j]);

        try
        {
            DropPodUtility.DropThingGroupsNear(cell, map, new List<List<Thing>> { podThings }, openDelay: 110, instaDrop: false,
                leaveSlag: false, canRoofPunch: false, forbid: true, allowFogged: true, canTransfer: false, faction: defenders);
            int launched = podThings.Count;
            batch.StagedPawns.Clear();
            batch.NextIndex += launched;
            batch.Remaining -= launched;
            batch.Attempts = 0;
            batch.NextRetryTick = 0;
            if (batch.Remaining <= 0) pendingCompanyDrops.RemoveAt(0);
        }
        catch (Exception ex)
        {
            batch.Attempts++;
            batch.NextRetryTick = now + RetryBackoffTicks;
            Log.Error($"[MCW] Staggered HQ drop failed (attempt {batch.Attempts}), aborting staged pawns and retrying in {RetryBackoffTicks} ticks: {ex}");
            for (int j = 0; j < batch.StagedPawns.Count; j++) AbortPendingPawn(batch.StagedPawns[j]);
            batch.StagedPawns.Clear();
        }
    }
    private void StepPendingAllianceWaves()
    {
        if (pendingAllianceWaves.Count == 0) return;
        var alliance = Find.FactionManager?.FirstFactionOfDef(MCW_DefOf.MCW_Alliance_Faction);
        if (alliance == null || alliance.defeated || alliance.HostileTo(Faction.OfPlayer) || Story.Current.Victory)
        {
            pendingAllianceWaves.Clear();
            return;
        }

        var wave = pendingAllianceWaves[0];
        if (wave == null || wave.IsFinished)
        {
            pendingAllianceWaves.RemoveAt(0);
            return;
        }

        int now = Find.TickManager?.TicksGame ?? 0;
        if (now < wave.NextRetryTick) return;

        if (wave.CachedEntries == null || wave.CachedEntries.Count == 0)
        {
            var origin = wave.EntryOrigin.IsValid ? wave.EntryOrigin : map.Center;
            wave.CachedEntries = MissionBuildings.FindEdgeEntries(map, origin);
            if (wave.CachedEntries.Count == 0)
            {
                wave.Attempts++;
                wave.NextRetryTick = now + RetryBackoffTicks;
                if (wave.Attempts == 1 || wave.Attempts % 10 == 0)
                    Log.Warning($"[MCW] Alliance reinforcement has no valid edge entry near {origin} (attempt {wave.Attempts}); retrying in {RetryBackoffTicks} ticks.");
                return;
            }
        }

        bool spawnRegular = wave.RegularRemaining > 0;
        string kindName = spawnRegular ? wave.RegularKind : wave.SpecialKind;
        var def = string.IsNullOrEmpty(kindName) ? null : DefDatabase<PawnKindDef>.GetNamedSilentFail(kindName);
        if (def == null)
        {
            Log.Error($"[MCW] Alliance reinforcement PawnKindDef '{kindName ?? "<null>"}' missing; skipping broken sub-wave to prevent stall.");
            if (spawnRegular) wave.RegularRemaining = 0;
            else wave.SpecialRemaining = 0;
            if (wave.IsFinished) pendingAllianceWaves.RemoveAt(0);
            return;
        }

        var pawn = MissionBuildings.SafeGeneratePawn(new PawnGenerationRequest(def, alliance, forceGenerateNewPawn: true,
            canGeneratePawnRelations: true, mustBeCapableOfViolence: true,
            fixedBiologicalAge: def.race.race.Humanlike ? Rand.Range(20f, 35f) : null));
        if (pawn == null)
        {
            wave.Attempts++;
            wave.NextRetryTick = now + RetryBackoffTicks;
            if (wave.Attempts == 1 || wave.Attempts % 10 == 0)
                Log.Warning($"[MCW] Alliance reinforcement pawn generation returned null for {kindName} (attempt {wave.Attempts}); retrying in {RetryBackoffTicks} ticks.");
            return;
        }

        AllianceBelief.Apply(pawn);
        AllianceBattleLoadout.Apply(pawn);
        pawn.questTags ??= new List<string>();
        pawn.questTags.Add(AllianceBattleOrders.FighterTag);
        if (pawn.GetComp<CompMinchoCore>() is { Active: false } core) core.Active = true;

        var entryCell = wave.CachedEntries[wave.SpawnIndex % wave.CachedEntries.Count];
        if (!entryCell.InBounds(map) || !entryCell.Standable(map))
        {
            wave.CachedEntries = MissionBuildings.FindEdgeEntries(map, wave.EntryOrigin.IsValid ? wave.EntryOrigin : map.Center);
            if (wave.CachedEntries.Count == 0)
            {
                AbortPendingPawn(pawn);
                wave.Attempts++;
                wave.NextRetryTick = now + RetryBackoffTicks;
                return;
            }
            entryCell = wave.CachedEntries[wave.SpawnIndex % wave.CachedEntries.Count];
        }

        GenSpawn.Spawn(pawn, entryCell, map);
        var lord = map.lordManager.lords.FirstOrDefault(l => l.faction == alliance && l.LordJob is LordJob_AllianceBattle);
        if (lord != null) lord.AddPawn(pawn);
        else LordMaker.MakeNewLord(alliance, new LordJob_AllianceBattle(alliance), map, new List<Pawn> { pawn });

        wave.SpawnIndex++;
        wave.Attempts = 0;
        wave.NextRetryTick = 0;
        if (spawnRegular) wave.RegularRemaining--;
        else wave.SpecialRemaining--;
        if (wave.IsFinished) pendingAllianceWaves.RemoveAt(0);
    }
    private static bool TryFindDropCellNear(Map target, IntVec3 anchor, out IntVec3 cell)
    {
        bool Valid(IntVec3 c) => c.Standable(target) && !c.Roofed(target) && c.GetEdifice(target) == null;
        if (anchor.IsValid)
        {
            var candidates = new List<IntVec3>(128);
            foreach (var c in CellRect.CenteredOn(anchor, 12))
                if (c.InBounds(target) && Valid(c)) candidates.Add(c);
            if (candidates.Count > 0)
            {
                cell = candidates.RandomElement();
                return true;
            }
        }
        return CellFinderLoose.TryFindRandomNotEdgeCellWith(8, Valid, target, out cell);
    }
    internal void TrackDownedRetreat(Pawn pawn)
    {
        if (pawn == null || pawn.Dead || pawn.IsPrisoner || pawn.Faction?.def != MCW_DefOf.MCW_RecycleCorp_Faction) return;
        if (!pendingDownedRetreats.Contains(pawn)) pendingDownedRetreats.Add(pawn);
    }
    internal void MarkPostVictorySynced() => postVictoryRetreatSynced = true;
    private void SyncPostVictoryRetreatsOnce()
    {
        if (postVictoryRetreatSynced) return;
        var company = Find.FactionManager.FirstFactionOfDef(MCW_DefOf.MCW_RecycleCorp_Faction);
        if (!Story.Current.Victory && company is not { defeated: true }) return;
        postVictoryRetreatSynced = true;

        var pawns = map.mapPawns.AllPawnsSpawned;
        Dictionary<Faction, List<Pawn>> retreatByFaction = null;
        for (int i = 0; i < pawns.Count; i++)
        {
            var p = pawns[i];
            if (p == null || p.Dead || p.IsPrisoner || p.Faction?.def != MCW_DefOf.MCW_RecycleCorp_Faction) continue;
            if (p.Downed)
            {
                if (!pendingDownedRetreats.Contains(p)) pendingDownedRetreats.Add(p);
                continue;
            }
            var curLord = p.GetLord();
            if (curLord != null && curLord.faction == p.Faction && curLord.LordJob is LordJob_ExitMapBest && p.mindState?.duty != null)
                continue;
            curLord?.Notify_PawnLost(p, PawnLostCondition.ForcedToJoinOtherLord);
            p.jobs?.StopAll();
            if (p.mindState != null) p.mindState.enemyTarget = null;
            retreatByFaction ??= new Dictionary<Faction, List<Pawn>>();
            if (!retreatByFaction.TryGetValue(p.Faction, out var retreatList))
            {
                retreatList = new List<Pawn>();
                retreatByFaction[p.Faction] = retreatList;
            }
            retreatList.Add(p);
        }
        if (retreatByFaction != null) AssignRetreatLords(retreatByFaction);
    }
    public void QueueSpawnedPawn(Pawn pawn)
    {
        if (pawn == null || !pendingOrderSet.Add(pawn)) return;
        pendingOrderPawns.Add(pawn);
    }
    private void AssignRetreatLords(Dictionary<Faction, List<Pawn>> retreatByFaction)
    {
        var lords = map.lordManager.lords;
        foreach (var kv in retreatByFaction)
        {
            var faction = kv.Key;
            var retreatList = kv.Value;
            Lord exitLord = null;
            for (int l = 0; l < lords.Count; l++)
            {
                if (lords[l].faction == faction && lords[l].LordJob is LordJob_ExitMapBest)
                {
                    exitLord = lords[l];
                    break;
                }
            }
            if (exitLord != null) exitLord.AddPawns(retreatList);
            else LordMaker.MakeNewLord(faction, new LordJob_ExitMapBest(LocomotionUrgency.Sprint, canDig: false, canDefendSelf: false), map, retreatList);
        }
    }
    private void FlushPendingDownedRetreats()
    {
        if (pendingDownedRetreats.Count == 0) return;
        Dictionary<Faction, List<Pawn>> retreatByFaction = null;
        for (int i = pendingDownedRetreats.Count - 1; i >= 0; i--)
        {
            var p = pendingDownedRetreats[i];
            if (p == null || !p.Spawned || p.Map != map || p.Dead || p.IsPrisoner
                || p.Faction?.def != MCW_DefOf.MCW_RecycleCorp_Faction)
            {
                pendingDownedRetreats.RemoveAt(i);
                continue;
            }
            if (p.Downed) continue;
            pendingDownedRetreats.RemoveAt(i);
            var curLord = p.GetLord();
            if (curLord != null && curLord.faction == p.Faction && curLord.LordJob is LordJob_ExitMapBest && p.mindState?.duty != null)
                continue;
            curLord?.Notify_PawnLost(p, PawnLostCondition.ForcedToJoinOtherLord);
            p.jobs?.StopAll();
            if (p.mindState != null) p.mindState.enemyTarget = null;
            retreatByFaction ??= new Dictionary<Faction, List<Pawn>>();
            if (!retreatByFaction.TryGetValue(p.Faction, out var retreatList))
            {
                retreatList = new List<Pawn>();
                retreatByFaction[p.Faction] = retreatList;
            }
            retreatList.Add(p);
        }
        if (retreatByFaction != null) AssignRetreatLords(retreatByFaction);
    }
    private void FlushPendingOrderPawns(bool skipActiveOrders)
    {
        if (pendingOrderPawns.Count == 0) return;
        // 交换缓冲区后再处理，避免回调期间新生成的同批单位被 Clear 吞掉。
        var batch = pendingOrderPawns;
        pendingOrderPawns = workingOrderPawns;
        workingOrderPawns = batch;
        pendingOrderPawns.Clear();
        pendingOrderSet.Clear();

        bool victory = Story.Current.Victory;
        bool activeHq = !victory && IsActive(map);
        bool playerEntered = activeHq && Lifecycle.PlayerEntered;
        List<Pawn> activeBatch = null;
        Dictionary<Faction, List<Pawn>> retreatByFaction = null;

        for (int i = 0; i < batch.Count; i++)
        {
            var p = batch[i];
            if (p == null || !p.Spawned || p.Map != map || p.Dead || p.IsPrisoner
                || p.Faction?.def != MCW_DefOf.MCW_RecycleCorp_Faction)
                continue;

            bool hasFighterTag = p.questTags?.Contains(FighterTag) == true;
            if (victory || p.Faction.defeated)
            {
                if (p.Downed)
                {
                    if (!pendingDownedRetreats.Contains(p)) pendingDownedRetreats.Add(p);
                    continue;
                }
                var curLord = p.GetLord();
                if (curLord != null && curLord.faction == p.Faction && curLord.LordJob is LordJob_ExitMapBest && p.mindState?.duty != null)
                    continue;
                curLord?.Notify_PawnLost(p, PawnLostCondition.ForcedToJoinOtherLord);
                p.jobs?.StopAll();
                if (p.mindState != null) p.mindState.enemyTarget = null;
                retreatByFaction ??= new Dictionary<Faction, List<Pawn>>();
                if (!retreatByFaction.TryGetValue(p.Faction, out var retreatList))
                {
                    retreatList = new List<Pawn>();
                    retreatByFaction[p.Faction] = retreatList;
                }
                retreatList.Add(p);
                continue;
            }

            if (p.Downed || skipActiveOrders || (!hasFighterTag && !playerEntered)) continue;
            bool fleeing = p.MentalStateDef == MentalStateDefOf.PanicFlee || p.MentalStateDef == MCW_DefOf.GiveUpExit;
            if (!fleeing)
            {
                var curLord = p.GetLord();
                if (curLord != null && curLord.faction == p.Faction && p.mindState?.duty != null &&
                    (activeHq ? curLord.LordJob is LordJob_CompanyGuard : curLord.LordJob is LordJob_CompanyLastStand))
                    continue;
            }
            (activeBatch ??= new List<Pawn>()).Add(p);
        }
        batch.Clear();

        if (retreatByFaction != null) AssignRetreatLords(retreatByFaction);
        if (activeBatch != null) ApplyOrders(activeBatch);
    }
    public override void MapComponentTick()
    {
        int now = Find.TickManager.TicksGame;
        bool fullCheckTick = now % 60 == 0;
        SyncPostVictoryRetreatsOnce();
        FlushPendingOrderPawns(skipActiveOrders: fullCheckTick);
        if (fullCheckTick)
        {
            FlushPendingDownedRetreats();
            EnforceOrders();
        }
        if (IsHqMap && now % 300 == 0)
        {
            HeadquartersPerformance.TrimBattlefieldDebris(map);
        }

        bool activeBattle = IsHqMap && !Story.Current.Victory && Objective is { ComputerKilled: false };
        if (!activeBattle)
        {
            HeadquartersPerformance.SyncMapRegistration(this, false);
            if (pendingCompanyDrops.Count > 0 || pendingAllianceWaves.Count > 0) AbortPendingReinforcements();
            if (sentryIdleGuards.Count > 0) WakeAllSentryGuards();
            return;
        }

        HeadquartersPerformance.SyncMapRegistration(this, true);
        var defenders = Find.FactionManager.FirstFactionOfDef(MCW_DefOf.MCW_RecycleCorp_Faction);
        if (now % 15 == 0)
        {
            threatGrid ??= new HqThreatGrid(map);
            threatGrid.Rebuild(map, defenders, now);
            if (now % 30 == 0) UpdateSentryGuardStates(defenders, now);
        }

        var lifecycle = Lifecycle;
        if (!lifecycle.PlayerEntered)
        {
            lifecycle.ObservePlayer();
            if (!lifecycle.PlayerEntered) return;
        }

        if (NextHeadquartersDrop < 0) NextHeadquartersDrop = now + 2500;
        if (now >= NextHeadquartersDrop)
        {
            EnqueueHeadquartersDropWave();
            NextHeadquartersDrop = now + 2500;
        }

        // 每 2 tick 最多各生成 1 名敌方与友军增援，消除单帧 16 人生成尖峰，总兵力与空投 4 人舱完全不变。
        if ((now & 1) == 0)
        {
            if (pendingCompanyDrops.Count > 0) StepPendingCompanyDrops(defenders);
            if (pendingAllianceWaves.Count > 0) StepPendingAllianceWaves();
        }

        if (StartedAt < 0)
        {
            StartedAt = now; NextHomeRaid = now + 10000;
            Find.LetterStack.ReceiveLetter("MinchoCandyWars.Finale.CounterattackTitle".Translate(),
                "MinchoCandyWars.Finale.CounterattackWarning".Translate(), LetterDefOf.ThreatBig, new TargetInfo(map.Center,map));
        }
        if (now < NextHomeRaid) return;
        var home = Find.Maps.Where(m => m.IsPlayerHome && m != map).OrderBy(m => m.uniqueID).FirstOrDefault();
        if (home == null) return; // Keep a single due wave; do not accumulate a burst while no home exists.
        var company = defenders;
        int count = Math.Max(4, (Objective?.FinalScale ?? 4) * 2);
        if (DropCompany(home, company, count) == 0)
        {
            NextHomeRaid = now + 600;
            return;
        }
        NextHomeRaid = now + 20000;
        Find.LetterStack.ReceiveLetter("MinchoCandyWars.Finale.CounterattackTitle".Translate(),
            "MinchoCandyWars.Finale.CounterattackArrived".Translate(), LetterDefOf.ThreatBig, new TargetInfo(home.Center,home));
    }
    public static int DropCompany(Map target, Faction faction, int count, IntVec3? anchor = null)
    {
        if (faction == null || faction.defeated || Story.Current.Victory || count <= 0) return 0;
        var memberKind = DefDatabase<PawnKindDef>.GetNamedSilentFail("MCW_RecycleCorp_Member");
        var leaderKind = DefDatabase<PawnKindDef>.GetNamedSilentFail("MCW_RecycleCorp_Leader");
        if (memberKind == null && leaderKind == null) return 0;
        bool Valid(IntVec3 c) => c.Standable(target) && !c.Roofed(target) && c.GetEdifice(target) == null;

        // 同一方向/同批最多 4 人合乘一个空投舱，避免单波刷出 16 个独立空投舱与重复扫图造成卡顿。
        List<IntVec3> anchorCandidates = null;
        if (anchor.HasValue)
        {
            anchorCandidates = new List<IntVec3>(256);
            foreach (var c in CellRect.CenteredOn(anchor.Value, 12))
                if (c.InBounds(target) && Valid(c)) anchorCandidates.Add(c);
            if (anchorCandidates.Count == 0) return 0;
        }

        int sent = 0;
        const int podCapacity = 4;
        for (int batchStart = 0; batchStart < count; batchStart += podCapacity)
        {
            int batchSize = Math.Min(podCapacity, count - batchStart);
            IntVec3 cell;
            if (anchorCandidates != null)
            {
                cell = anchorCandidates.RandomElement();
            }
            else if (!CellFinderLoose.TryFindRandomNotEdgeCellWith(8, Valid, target, out cell))
            {
                continue;
            }

            var podThings = new List<Thing>(batchSize);
            for (int j = 0; j < batchSize; j++)
            {
                int i = batchStart + j;
                var kind = (i % 4 == 3 ? leaderKind : memberKind) ?? memberKind ?? leaderKind;
                var pawn = MissionBuildings.SafeGeneratePawn(new PawnGenerationRequest(kind, faction, forceGenerateNewPawn: true, canGeneratePawnRelations: false));
                if (pawn == null) continue;
                pawn.questTags ??= new List<string>();
                pawn.questTags.Add(FighterTag);
                podThings.Add(pawn);
            }
            if (podThings.Count == 0) continue;

            // 必须用 DropThingGroupsNear 传入单组 List<List<Thing>>，原版 DropThingsNear 会把每个 Thing 拆成独立单人舱。
            DropPodUtility.DropThingGroupsNear(cell, target, new List<List<Thing>> { podThings }, openDelay: 110, instaDrop: false,
                leaveSlag: false, canRoofPunch: false, forbid: true, allowFogged: true, canTransfer: false, faction: faction);
            sent += podThings.Count;
        }
        return sent;
    }
    void RestoreGarrison(List<Pawn> pawns)
    {
        var center = map.Center;
        var lords = map.lordManager.lords;
        Dictionary<(Faction, IntVec3), List<Pawn>> pendingByPost = null;

        for (int idx = 0; idx < pawns.Count; idx++)
        {
            var pawn = pawns[idx];
            if (pawn.MentalStateDef == MentalStateDefOf.PanicFlee || pawn.MentalStateDef == MCW_DefOf.GiveUpExit)
                pawn.MentalState.RecoverFromState();
            var curLord = pawn.GetLord();
            if (curLord != null && curLord.faction == pawn.Faction && curLord.LordJob is LordJob_CompanyGuard && pawn.mindState?.duty != null)
                continue;

            IntVec3 post;
            if (pawn.kindDef == MCW_DefOf.MCW_RecycleCorp_Leader)
            {
                post = center;
            }
            else
            {
                post = center + GuardPostOffsets[0];
                int bestDist = post.DistanceToSquared(pawn.Position);
                for (int k = 1; k < GuardPostOffsets.Length; k++)
                {
                    var cand = center + GuardPostOffsets[k];
                    int dist = cand.DistanceToSquared(pawn.Position);
                    if (dist < bestDist) { bestDist = dist; post = cand; }
                }
            }

            curLord?.Notify_PawnLost(pawn, PawnLostCondition.ForcedToJoinOtherLord);
            pawn.jobs.StopAll();
            if (pawn.carryTracker.CarriedThing != null)
                pawn.carryTracker.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Near, out _);

            var key = (pawn.Faction, post);
            pendingByPost ??= new Dictionary<(Faction, IntVec3), List<Pawn>>();
            if (!pendingByPost.TryGetValue(key, out var batch))
            {
                batch = new List<Pawn>();
                pendingByPost[key] = batch;
            }
            batch.Add(pawn);
        }

        if (pendingByPost == null) return;
        foreach (var kv in pendingByPost)
        {
            var (faction, post) = kv.Key;
            var batch = kv.Value;
            Lord lord = null;
            for (int l = 0; l < lords.Count; l++)
            {
                var candLord = lords[l];
                if (candLord.faction == faction && candLord.LordJob is LordJob_CompanyGuard guard && guard.Post == post)
                {
                    lord = candLord;
                    break;
                }
            }
            if (lord != null) lord.AddPawns(batch);
            else LordMaker.MakeNewLord(faction, new LordJob_CompanyGuard(post), map, batch);
        }
    }
    public void EnforceOrders()
    {
        if (Story.Current.Victory) return;
        var all = map.mapPawns.AllPawnsSpawned;
        if (all.Count == 0) return;
        bool activeHq = IsHqMap && Objective is { ComputerKilled: false };
        List<Pawn> needy = null;
        for (int i = 0; i < all.Count; i++)
        {
            var p = all[i];
            if (p.Dead || p.Downed || p.IsPrisoner || p.Faction?.def != MCW_DefOf.MCW_RecycleCorp_Faction || p.Faction.defeated)
                continue;
            if (!activeHq && p.questTags?.Contains(FighterTag) != true)
                continue;
            bool fleeing = p.MentalStateDef == MentalStateDefOf.PanicFlee || p.MentalStateDef == MCW_DefOf.GiveUpExit;
            if (!fleeing)
            {
                var curLord = p.GetLord();
                if (curLord != null && curLord.faction == p.Faction && p.mindState?.duty != null &&
                    (activeHq ? curLord.LordJob is LordJob_CompanyGuard : curLord.LordJob is LordJob_CompanyLastStand))
                    continue;
            }
            (needy ??= new List<Pawn>()).Add(p);
        }
        if (needy != null) ApplyOrders(needy);
    }
    public void EnforcePawnOrders(Pawn pawn)
    {
        if (IsFighter(pawn) && !pawn.Dead && !pawn.Downed) ApplyOrders(new List<Pawn> { pawn });
    }
    private void ApplyOrders(List<Pawn> pawns)
    {
        if (pawns.Count == 0) return;
        if (IsActive(map)) { RestoreGarrison(pawns); return; }
        var lords = map.lordManager.lords;
        Dictionary<Faction, List<Pawn>> joinByFaction = null;
        for (int i = 0; i < pawns.Count; i++)
        {
            var pawn = pawns[i];
            if (pawn.MentalStateDef == MentalStateDefOf.PanicFlee || pawn.MentalStateDef == MCW_DefOf.GiveUpExit)
                pawn.MentalState.RecoverFromState();
            var curLord = pawn.GetLord();
            if (curLord != null && curLord.faction == pawn.Faction && curLord.LordJob is LordJob_CompanyLastStand && pawn.mindState?.duty != null)
                continue;
            curLord?.Notify_PawnLost(pawn, PawnLostCondition.ForcedToJoinOtherLord);
            pawn.jobs.StopAll();
            if (pawn.carryTracker.CarriedThing != null)
                pawn.carryTracker.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Near, out _);
            joinByFaction ??= new Dictionary<Faction, List<Pawn>>();
            if (!joinByFaction.TryGetValue(pawn.Faction, out var batch))
            {
                batch = new List<Pawn>();
                joinByFaction[pawn.Faction] = batch;
            }
            batch.Add(pawn);
        }
        if (joinByFaction == null) return;
        foreach (var kv in joinByFaction)
        {
            var faction = kv.Key;
            var batch = kv.Value;
            Lord lord = null;
            for (int l = 0; l < lords.Count; l++)
            {
                if (lords[l].faction == faction && lords[l].LordJob is LordJob_CompanyLastStand)
                {
                    lord = lords[l];
                    break;
                }
            }
            if (lord != null) lord.AddPawns(batch);
            else LordMaker.MakeNewLord(faction, new LordJob_CompanyLastStand(faction), map, batch);
        }
    }
}
[HarmonyPatch(typeof(Pawn),nameof(Pawn.SpawnSetup))]
static class CompanyDropOrders
{
    static void Postfix(Pawn __instance)
    {
        if (__instance == null || !__instance.Spawned || __instance.Map == null) return;

        // 活跃终局地图上有非回收公司活体单位落地/入场时，0 延迟唤醒附近区块炮塔与站岗守卫。
        if (!__instance.Dead && __instance.Faction?.def != MCW_DefOf.MCW_RecycleCorp_Faction
            && HeadquartersPerformance.TryGetActiveCombat(__instance.Map, out var activeCombat))
        {
            var company = Find.FactionManager?.FirstFactionOfDef(MCW_DefOf.MCW_RecycleCorp_Faction);
            if (__instance.Faction == Faction.OfPlayer || (company != null && __instance.HostileTo(company)))
                activeCombat.NotifyCombatWake(__instance.Position, __instance);
        }

        if (__instance.IsPrisoner || __instance.Faction?.def != MCW_DefOf.MCW_RecycleCorp_Faction)
            return;
        if (__instance.questTags?.Contains(HeadquartersCombat.FighterTag) == true
            || __instance.Map.GetComponent<HeadquartersLifecycle>()?.PlayerEntered == true)
            __instance.Map.GetComponent<HeadquartersCombat>()?.QueueSpawnedPawn(__instance);
    }
}
[HarmonyPatch(typeof(MentalStateHandler),nameof(MentalStateHandler.TryStartMentalState))]
static class CompanyNoPanic
{
    static bool Prefix(MentalStateDef stateDef,Pawn ___pawn)
        => !HeadquartersCombat.IsFighter(___pawn) || stateDef != MentalStateDefOf.PanicFlee && stateDef != MCW_DefOf.GiveUpExit;
}

