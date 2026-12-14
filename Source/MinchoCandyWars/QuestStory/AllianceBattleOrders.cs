using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace MinchoCandyWars.QuestStory;

public class LordJob_AllianceBattle : LordJob_AssaultColony
{
    public LordJob_AllianceBattle() { }
    public LordJob_AllianceBattle(Faction faction) : base(faction, canKidnap:false, canTimeoutOrFlee:false,
        sappers:false, useAvoidGridSmart:false, canSteal:false, breachers:false, canPickUpOpportunisticWeapons:false) { }
    public override bool AddFleeToil => false;
    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        graph.AddToil(new LordToil_AssaultColony());
        return graph;
    }
}

public class AllianceBattleOrders : MapComponent
{
    public const string FighterTag = "MCW_AllianceBattle";
    public AllianceBattleOrders(Map map) : base(map) { }
    public static bool IsFighter(Pawn pawn) => pawn?.questTags?.Contains(FighterTag) == true
        && pawn.Faction?.def == MCW_DefOf.MCW_Alliance_Faction && !pawn.Faction.defeated
        && !pawn.Faction.HostileTo(Faction.OfPlayer) && !pawn.IsPrisoner && pawn.GetLord()?.LordJob is not LordJob_ExitMapBest;

    internal static void StandDown(Map map)
    {
        var leavers = new List<Pawn>();
        foreach (var pawn in map.mapPawns.AllPawnsSpawned.ToList())
        {
            if (pawn.questTags?.Remove(FighterTag) != true || pawn.Faction?.def != MCW_DefOf.MCW_Alliance_Faction
                || pawn.Dead || pawn.IsPrisoner || pawn.GetLord()?.LordJob is LordJob_ExitMapBest) continue;
            pawn.GetLord()?.Notify_PawnLost(pawn, PawnLostCondition.ForcedToJoinOtherLord);
            pawn.mindState.enemyTarget = null;
            if (pawn.Downed) continue;
            pawn.jobs.StopAll();
            leavers.Add(pawn);
        }
        foreach (var group in leavers.GroupBy(p => p.Faction))
            LordMaker.MakeNewLord(group.Key, new LordJob_ExitMapBest(LocomotionUrgency.Jog, canDig: false, canDefendSelf: true), map, group.ToList());
    }
    public override void MapComponentTick() { if (Find.TickManager.TicksGame % 120 == 0) Enforce(); }
    public void Enforce()
    {
        var all = map.mapPawns.AllPawnsSpawned;
        if (all.Count == 0) return;
        if (Story.Current.Victory)
        {
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].questTags?.Contains(FighterTag) == true) { StandDown(map); return; }
            }
            return;
        }
        Dictionary<Faction, List<Pawn>>? joinByFaction = null;
        for (int i = 0; i < all.Count; i++)
        {
            var pawn = all[i];
            if (pawn.Dead || pawn.Downed || !IsFighter(pawn)) continue;
            // Old generated support squads may still hold the previously assigned charge rifles.
            if (pawn.RaceProps.Humanlike && (pawn.equipment?.Primary == null || !pawn.equipment.Primary.def.defName.StartsWith("MCW_")))
                AllianceBattleLoadout.Apply(pawn);
            if (pawn.MentalStateDef == MentalStateDefOf.PanicFlee || pawn.MentalStateDef == MCW_DefOf.GiveUpExit)
                pawn.MentalState.RecoverFromState();
            var curLord = pawn.GetLord();
            if (curLord != null && curLord.faction == pawn.Faction && curLord.LordJob is LordJob_AllianceBattle && pawn.mindState?.duty != null)
                continue;
            curLord?.Notify_PawnLost(pawn, PawnLostCondition.ForcedToJoinOtherLord);
            pawn.jobs.StopAll();
            joinByFaction ??= new Dictionary<Faction, List<Pawn>>();
            if (!joinByFaction.TryGetValue(pawn.Faction, out var batch))
            {
                batch = new List<Pawn>();
                joinByFaction[pawn.Faction] = batch;
            }
            batch.Add(pawn);
        }
        if (joinByFaction == null) return;
        var lords = map.lordManager.lords;
        foreach (var kv in joinByFaction)
        {
            var faction = kv.Key;
            var batch = kv.Value;
            Lord? existingLord = null;
            for (int l = 0; l < lords.Count; l++)
            {
                if (lords[l].faction == faction && lords[l].LordJob is LordJob_AllianceBattle)
                {
                    existingLord = lords[l];
                    break;
                }
            }
            if (existingLord != null) existingLord.AddPawns(batch);
            else LordMaker.MakeNewLord(faction, new LordJob_AllianceBattle(faction), map, batch);
        }
    }
}

[HarmonyPatch(typeof(MentalStateHandler),nameof(MentalStateHandler.TryStartMentalState))]
static class AllianceBattleNoPanic
{
    static bool Prefix(MentalStateDef stateDef, Pawn ___pawn)
        => !AllianceBattleOrders.IsFighter(___pawn) || stateDef != MentalStateDefOf.PanicFlee && stateDef != MCW_DefOf.GiveUpExit;
}

// These two old ThingDefs must remain readable until old saves no longer contain them.
public class LegacyWarMarker : Building { }
public class LegacyWarMarkerCleanup : MapComponent
{
    public LegacyWarMarkerCleanup(Map map) : base(map) { }
    public override void FinalizeInit() { base.FinalizeInit(); RemoveMarkers(); }
    public void RemoveMarkers()
    {
        foreach (var name in new[] { "MCW_RecyclePortal", "MCW_MinchoBeacon" })
        {
            var markers = map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed(name));
            for (int i = markers.Count - 1; i >= 0; i--) markers[i].Destroy(DestroyMode.Vanish);
        }
    }
}
