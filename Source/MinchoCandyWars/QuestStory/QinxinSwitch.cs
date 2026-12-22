#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using MinchoCandyWars;
using MinchoCandyWars.Abilities.MechaCandy;
using MinchoCandyWars.Gizmos;
using RimWorld;
using UnityEngine;
using Verse;

namespace MinchoCandyWars.QuestStory;

// Only the actual invited leader gets free ornament switches.
[HarmonyPatch(typeof(CompMinchoCore), nameof(CompMinchoCore.CompGetGizmosExtra))]
static class QinxinSwitch
{
    static readonly string[] Candies = ["MechaCandy", "NectarCandy", "AmberonCandy", "PrismCandy", "LinglonCandy"];
    static readonly string[] Items = ["MCW_MechaCandyChangeItem", "MCW_NectarCandyChangeItem", "MCW_AmberonCandyChangeItem", "MCW_PrismCandyChangeItem", "MCW_LinglonCandyChangeItem"];

    static bool IsCasting(Pawn pawn) =>
        pawn.stances?.curStance is Stance_Warmup ||
        pawn.abilities?.AllAbilitiesForReading.Any(a => a.Casting) == true;

    static bool CanSwitch(CompMinchoCore core)
    {
        if (Current.Game == null || core?.pawn == null) return false;
        var pawn = core.pawn;
        if (pawn.Dead || pawn.Destroyed || !core.Active || !core.ShowAbilityGizmos) return false;
        if (pawn.Faction != Faction.OfPlayer) return false;
        var story = Story.Current;
        return story?.Chiefs != null && story.Chiefs.ElementAtOrDefault(0) == pawn &&
            !IsCasting(pawn) && Hediff_MechBoost.HostFor(pawn) == null;
    }

    static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> __result, CompMinchoCore __instance)
    {
        foreach (var gizmo in __result) yield return gizmo;
        if (!CanSwitch(__instance)) yield break;

        yield return new Command_Action
        {
            defaultLabel = "MinchoCandyWars.ChiefCommand.SwitchMenu".Translate(),
            defaultDesc = "MinchoCandyWars.ChiefCommand.SwitchDesc".Translate(),
            icon = ResolveIcon(__instance.CurrentCandyType),
            groupable = false,
            action = () => OpenMenu(__instance)
        };
    }

    static Texture2D ResolveIcon(CandyTypeDef currentCandy)
    {
        if (currentCandy != null)
        {
            int idx = Array.IndexOf(Candies, currentCandy.defName);
            if (idx >= 0)
            {
                var itemIcon = DefDatabase<ThingDef>.GetNamedSilentFail(Items[idx])?.uiIcon;
                if (itemIcon != null) return itemIcon;
            }
        }
        return MinchoCandyGizmo.cookieTexture ?? BaseContent.BadTex;
    }

    static void OpenMenu(CompMinchoCore core)
    {
        if (!CanSwitch(core)) return;
        var options = new List<FloatMenuOption>(Candies.Length);
        for (int i = 0; i < Candies.Length; i++)
        {
            var candy = DefDatabase<CandyTypeDef>.GetNamedSilentFail(Candies[i]);
            if (candy == null) continue;
            var itemIcon = DefDatabase<ThingDef>.GetNamedSilentFail(Items[i])?.uiIcon;
            bool isCurrent = core.CurrentCandyType == candy;
            string label = isCurrent
                ? "MinchoCandyWars.ChiefCommand.SwitchCurrent".Translate(candy.LabelCap)
                : "MinchoCandyWars.ChiefCommand.Switch".Translate(candy.LabelCap);
            var targetCandy = candy;
            Action switchAction = isCurrent ? null : () =>
            {
                if (!CanSwitch(core) || core.CurrentCandyType == targetCandy) return;
                core.SwitchCandyTypeWithCooldown(targetCandy);
            };
            options.Add(itemIcon != null
                ? new FloatMenuOption(label, switchAction, itemIcon, Color.white)
                : new FloatMenuOption(label, switchAction));
        }
        if (options.Count > 0) Find.WindowStack.Add(new FloatMenu(options));
    }
}
