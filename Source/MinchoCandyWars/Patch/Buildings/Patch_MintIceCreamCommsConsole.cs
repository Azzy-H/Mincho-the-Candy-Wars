using System.Collections.Generic;
using HarmonyLib;
using MinchoCandyWars.StellarisEvent;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MinchoCandyWars.Buildings
{
    /// <summary>
    /// Harmony 补丁：
    /// 1. 让 Building_MintIceCreamCommsConsole 在通讯台系统（CommsConsoleUtility）中被正确识别。
    /// 2. 在原版通讯台（Building_CommsConsole）的右键菜单列表中也提供「联络珉巧同盟」入口。
    /// </summary>
    [HarmonyPatch]
    public static class Patch_MintIceCreamCommsConsole
    {
        /// <summary>
        /// Postfix：让 CommsConsoleUtility.PlayerHasPoweredCommsConsole 也识别我们的通讯台
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(typeof(CommsConsoleUtility), nameof(CommsConsoleUtility.PlayerHasPoweredCommsConsole),
            typeof(Map))]
        public static void PlayerHasPoweredCommsConsole_Postfix(Map map, ref bool __result)
        {
            if (__result)
            {
                return;
            }

            foreach (Building_MintIceCreamCommsConsole item in
                     map.listerBuildings.AllBuildingsColonistOfClass<Building_MintIceCreamCommsConsole>())
            {
                if (item.CanUseCommsNow)
                {
                    __result = true;
                    return;
                }
            }
        }

        /// <summary>
        /// 为原版通讯台与薄荷冰淇淋通讯台构建统一的右键「联络珉巧同盟」选项。
        /// 与底部 Gizmo 保持一致的解锁条件（MCW_QS1_CorpDecided == true 且事件可触发）。
        /// </summary>
        internal static FloatMenuOption? TryCreateAllianceContactOption(Building console, bool canUseNow, Pawn myPawn)
        {
            if (!canUseNow || console == null || myPawn == null) return null;
            if (console.Faction != Faction.OfPlayer) return null;
            if (!myPawn.CanReach(console, PathEndMode.InteractionCell, Danger.Some)) return null;
            if (myPawn.health?.capacities == null || !myPawn.health.capacities.CapableOf(PawnCapacityDefOf.Talking)) return null;

            var eventDef = MCW_EventDefOf.MCW_Event_AllianceGreeting;
            if (eventDef == null) return null;

            var flag = StellarisEventFlagManager.GetFlag("MCW_QS1_CorpDecided");
            if (flag == null || flag.valueType != FlagValueType.Bool || !flag.boolValue) return null;
            if (!eventDef.CanTrigger()) return null;

            Faction? allianceFaction = Find.FactionManager?.FirstFactionOfDef(MCW_DefOf.MCW_Alliance_Faction);
            string baseLabel = allianceFaction != null
                ? "CallOnRadio".Translate(allianceFaction.Name).RawText
                : "MinchoCandyWars.AllianceContact.Label".Translate().RawText;
            string label = $"{baseLabel} ({QuestStory.Relations.Summary})";
            Texture2D icon = ContentFinder<Texture2D>.Get("UI/Factions/MCW_Alliance_Faction", false);

            return new FloatMenuOption(
                label,
                () => StellarisEventManager.FireEvent(eventDef),
                icon,
                Color.white,
                MenuOptionPriority.InitiateSocial);
        }

        /// <summary>
        /// Postfix：原版通讯台右键菜单追加「联络珉巧同盟」选项。
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(typeof(Building_CommsConsole), nameof(Building_CommsConsole.GetFloatMenuOptions))]
        public static void VanillaCommsConsole_GetFloatMenuOptions_Postfix(
            Building_CommsConsole __instance,
            Pawn myPawn,
            ref IEnumerable<FloatMenuOption> __result)
        {
            var option = TryCreateAllianceContactOption(__instance, __instance.CanUseCommsNow, myPawn);
            if (option == null) return;

            var list = new List<FloatMenuOption>(__result);
            // 若原版通讯台已因不可达/失语/停电等返回唯一禁用项，不绕过原版限制。
            if (list.Count == 1 && list[0].action == null) return;
            list.Insert(0, option);
            __result = list;
        }
    }
}
