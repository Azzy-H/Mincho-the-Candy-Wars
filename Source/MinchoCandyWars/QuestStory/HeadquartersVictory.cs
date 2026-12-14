using RimWorld;
using MinchoCandyWars.StellarisEvent;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;
using Verse.AI;

namespace MinchoCandyWars.QuestStory;

public static class HeadquartersVictory
{
    public static void Apply(Map headquarters)
    {
        MCW_PermanentEnemyRestorer.ClearCompanyEnemy();
        MCW_PermanentEnemyRestorer.ApplyAll();
        if (headquarters != null) AllianceBattleOrders.StandDown(headquarters);
        var company = Find.FactionManager.FirstFactionOfDef(MCW_DefOf.MCW_RecycleCorp_Faction);
        if (company == null) return;
        company.defeated = true;
        // Retain the faction object: existing pawns and old saves still reference it.
        foreach (var other in Find.FactionManager.AllFactionsListForReading)
            if (other != company && (other.IsPlayer || other.def == MCW_DefOf.MCW_Alliance_Faction))
                {
                    // SetRelationDirect rejects goodwill-based factions; write both saved relations.
                    company.RelationWith(other).baseGoodwill = 0;
                    other.RelationWith(company).baseGoodwill = 0;
                    company.RelationWith(other).kind = FactionRelationKind.Neutral;
                    other.RelationWith(company).kind = FactionRelationKind.Neutral;
                }
        foreach (var battlefield in Find.Maps.ToList())
        {
            var combat = battlefield.GetComponent<HeadquartersCombat>();
            var leavers = new List<Pawn>();
            var pawns = battlefield.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                var p = pawns[i];
                if (p.Faction != company || p.Dead || p.IsPrisoner) continue;
                if (p.Downed)
                {
                    combat?.TrackDownedRetreat(p);
                    continue;
                }
                if (p.GetLord()?.LordJob is LordJob_ExitMapBest) continue;
                leavers.Add(p);
            }
            foreach (var pawn in leavers)
            {
                pawn.GetLord()?.Notify_PawnLost(pawn, PawnLostCondition.ForcedToJoinOtherLord);
                pawn.jobs.StopAll();
                pawn.mindState.enemyTarget = null;
            }
            if (leavers.Count > 0)
                LordMaker.MakeNewLord(company, new LordJob_ExitMapBest(LocomotionUrgency.Sprint, canDig: false, canDefendSelf: false), battlefield, leavers);
            combat?.MarkPostVictorySynced();
        }
        foreach (var parent in Find.WorldObjects.AllWorldObjects.OfType<MapParent>().Where(p => p.Faction == company).ToList())
        {
            // A loaded battlefield may contain the player's party and loot. Keep it as neutral ruins.
            if (parent.HasMap) parent.SetFaction(null);
            else parent.Destroy();
        }
    }
}
