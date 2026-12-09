using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace MinchoCandyWars.Patch;

[HarmonyPatch(typeof(ThingWithComps), nameof(ThingWithComps.DrawColor), MethodType.Getter)]
internal static class NurseApparelColor
{
    internal static bool UsesFixedPalette(BuildableDef def) =>
        def is ThingDef { defName: "MCW_NurseOutfit" or "MCW_NurseCap" or "MCW_Qipao" };

    public static void Postfix(ThingWithComps __instance, ref Color __result)
    {
        if (__instance is Apparel && UsesFixedPalette(__instance.def))
            __result = Color.white;
    }
}

[HarmonyPatch(typeof(BuildableDef), nameof(BuildableDef.GetColorForStuff))]
internal static class NurseApparelStuffColor
{
    public static bool Prefix(BuildableDef __instance, ref Color __result)
    {
        if (!NurseApparelColor.UsesFixedPalette(__instance))
            return true;

        __result = Color.white;
        return false;
    }
}
