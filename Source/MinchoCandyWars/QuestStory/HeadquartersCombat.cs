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
public class HeadquartersCombat : MapComponent
{
    public const string FighterTag = "MCW_FinaleFighter";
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
    public override void ExposeData()
    {
        base.ExposeData(); Scribe_Values.Look(ref StartedAt,"companyAttackStarted",-1);
        Scribe_Values.Look(ref NextHomeRaid,"companyNextHomeRaid",-1);
        Scribe_Values.Look(ref NextHeadquartersDrop,"companyNextHeadquartersDrop",-1);
    }
    public override void MapRemoved()
    {
        base.MapRemoved();
        pendingOrderPawns.Clear();
        pendingOrderSet.Clear();
        workingOrderPawns.Clear();
        pendingDownedRetreats.Clear();
        postVictoryRetreatSynced = false;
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
        if (!IsHqMap || Story.Current.Victory || Objective is not { ComputerKilled: false }) return;
        var lifecycle = Lifecycle;
        if (!lifecycle.PlayerEntered)
        {
            lifecycle.ObservePlayer();
            if (!lifecycle.PlayerEntered) return;
        }
        if (NextHeadquartersDrop < 0) NextHeadquartersDrop = now + 2500;
        if (now >= NextHeadquartersDrop)
        {
            var defenders = Find.FactionManager.FirstFactionOfDef(MCW_DefOf.MCW_RecycleCorp_Faction);
            foreach (var direction in GenAdj.CardinalDirections)
                DropCompany(map, defenders, 4, map.Center + direction * (HeadquartersLayout.Radius + 7));
            NextHeadquartersDrop = now + 2500;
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
        var company = Find.FactionManager.FirstFactionOfDef(MCW_DefOf.MCW_RecycleCorp_Faction);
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
        if (__instance == null || !__instance.Spawned || __instance.Map == null || __instance.IsPrisoner
            || __instance.Faction?.def != MCW_DefOf.MCW_RecycleCorp_Faction)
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

