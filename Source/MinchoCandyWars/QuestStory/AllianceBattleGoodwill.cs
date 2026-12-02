using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MinchoCandyWars.QuestStory;

static class AllianceBattleGoodwill
{
    [ThreadStatic] static Site? currentSite;
    [ThreadStatic] static Faction? exactRewardFaction;

    static bool Protects(Site? site)
    {
        if (site == null) return false;
        if (site.parts.Any(part => part.def.defName is
            "MCW_AllianceOutpost" or "MCWQ101_RecycleOutpost" or "MCW_RecycleHQ")) return true;

        // Early B3 quests generated a vanilla Outpost. Match the saved quest's actual world object.
        return site.parts.Any(part => part.def.defName == "Outpost") &&
            Find.QuestManager.QuestsListForReading.Any(quest =>
                quest.root?.defName == "MCW_QuestB3_RecycleOutpost" &&
                quest.PartsListForReading.OfType<QuestPart_SpawnWorldObject>().Any(part => part.worldObject == site));
    }

    static bool IsPlayerAlliancePair(Faction faction, Faction? other) =>
        (faction.IsPlayer && other?.def == MCW_DefOf.MCW_Alliance_Faction) ||
        (other?.IsPlayer == true && faction.def == MCW_DefOf.MCW_Alliance_Faction);

    // The site can remain open after the quest has paid out. Its parts also identify it in older saves.
    static void Enter(Site? site, out Site? previous)
    {
        previous = currentSite;
        if (Protects(site)) currentSite = site;
    }

    static void Restore(Site? __state) => currentSite = __state;

    static bool IsBattlePenalty(HistoryEventDef? reason) => reason?.defName is
        "AttackedSettlement" or "AttackedBuilding" or "DestroyedBuilding" or
        "AttackedMember" or "MemberCrushed" or "MemberNeutrallyDied" or "MemberKilled" or
        "MemberCaptured" or "MemberStripped" or "UsedHarmfulAbility" or "UsedHarmfulItem";

    [HarmonyPatch(typeof(Faction), nameof(Faction.TryAffectGoodwillWith))]
    static class PreventBattlePenalty
    {
        static bool Prefix(Faction __instance, Faction other, int goodwillChange,
            HistoryEventDef? reason, GlobalTargetInfo? lookTarget)
        {
            if (goodwillChange >= 0 || !IsPlayerAlliancePair(__instance, other) || !IsBattlePenalty(reason))
                return true;

            var targetSite = lookTarget?.Map?.Parent as Site ?? lookTarget?.WorldObject as Site;
            return !Protects(targetSite) && currentSite == null;
        }
    }

    [HarmonyPatch(typeof(Faction), nameof(Faction.SetRelationDirect))]
    static class PreventDirectBattleHostility
    {
        static bool Prefix(Faction __instance, Faction __0, FactionRelationKind __1, string? __3) =>
            currentSite == null || __1 != FactionRelationKind.Hostile || __3 != null || !IsPlayerAlliancePair(__instance, __0);
    }

    // The entry penalties and some casualty penalties have no look target.
    [HarmonyPatch(typeof(SettlementUtility), nameof(SettlementUtility.AffectRelationsOnAttacked))]
    static class CaravanEntry
    {
        static void Prefix(MapParent __0, out Site? __state) => Enter(__0 as Site, out __state);
        static void Finalizer(Site? __state) => Restore(__state);
    }

    [HarmonyPatch(typeof(TransportersArrivalAction_VisitSite), nameof(TransportersArrivalAction_VisitSite.Arrived))]
    static class TransportEntry
    {
        static void Prefix(Site ___site, out Site? __state) => Enter(___site, out __state);
        static void Finalizer(Site? __state) => Restore(__state);
    }

    [HarmonyPatch(typeof(Game), nameof(Game.DeinitAndRemoveMap))]
    static class MapRemoval
    {
        static void Prefix(Map __0, out Site? __state) => Enter(__0.Parent as Site, out __state);
        static void Finalizer(Site? __state) => Restore(__state);
    }

    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberDied))]
    static class MemberDeath
    {
        static void Prefix(Map? map, out Site? __state) => Enter(map?.Parent as Site, out __state);
        static void Finalizer(Site? __state) => Restore(__state);
    }

    [HarmonyPatch]
    static class ParticipantNotifications
    {
        static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Faction), nameof(Faction.Notify_MemberTookDamage));
            yield return AccessTools.Method(typeof(Faction), nameof(Faction.Notify_BuildingTookDamage));
            yield return AccessTools.Method(typeof(Faction), nameof(Faction.Notify_BuildingRemoved));
            yield return AccessTools.Method(typeof(Faction), nameof(Faction.Notify_MemberExitedMap));
        }

        static void Prefix(Faction __instance, Thing __0, out Site? __state)
        {
            Enter(__instance.def == MCW_DefOf.MCW_Alliance_Faction ? __0.MapHeld?.Parent as Site : null, out __state);
        }

        static void Finalizer(Site? __state) => Restore(__state);
    }

    [HarmonyPatch]
    static class HarmfulAbilities
    {
        static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            var localTargets = new[] { typeof(LocalTargetInfo), typeof(LocalTargetInfo) };
            yield return AccessTools.DeclaredMethod(typeof(CompAbilityEffect), nameof(CompAbilityEffect.Apply), localTargets);
            yield return AccessTools.DeclaredMethod(typeof(CompAbilityEffect_Flashstorm), "ApplyGoodwillImpact");
            yield return AccessTools.DeclaredMethod(typeof(CompAbilityEffect_Neuroquake), nameof(CompAbilityEffect.Apply), localTargets);
            yield return AccessTools.DeclaredMethod(typeof(CompAbilityEffect_PsychicSlaughter), nameof(CompAbilityEffect.Apply), localTargets);
        }

        static void Prefix(CompAbilityEffect __instance, out Site? __state) =>
            Enter(__instance.parent.pawn.MapHeld?.Parent as Site, out __state);

        static void Finalizer(Site? __state) => Restore(__state);
    }

    [HarmonyPatch(typeof(CompTargetEffect_GoodwillImpact), nameof(CompTargetEffect_GoodwillImpact.DoEffectOn))]
    static class HarmfulItems
    {
        static void Prefix(Thing __1, out Site? __state) => Enter(__1.MapHeld?.Parent as Site, out __state);
        static void Finalizer(Site? __state) => Restore(__state);
    }

    internal static void PayOutpostReward(int amount)
    {
        var alliance = Find.FactionManager.FirstFactionOfDef(MCW_DefOf.MCW_Alliance_Faction);
        if (alliance == null || amount <= 0) return;

        var previous = exactRewardFaction;
        exactRewardFaction = alliance;
        try
        {
            alliance.TryAffectGoodwillWith(Faction.OfPlayer, amount, reason: HistoryEventDefOf.QuestGoodwillReward);
        }
        finally
        {
            exactRewardFaction = previous;
        }
    }

    [HarmonyPatch(typeof(Faction), nameof(Faction.CalculateAdjustedGoodwillChange))]
    static class ExactOutpostReward
    {
        // Honor B5's fixed reward while retaining vanilla caps, notifications and relationship thresholds.
        static bool Prefix(Faction __instance, Faction other, int goodwillChange, ref int __result)
        {
            if (__instance != exactRewardFaction || !other.IsPlayer || goodwillChange <= 0) return true;
            __result = goodwillChange;
            return false;
        }
    }
}
