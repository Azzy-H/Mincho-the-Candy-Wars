using HarmonyLib;
using RimWorld;
using Verse;

namespace MinchoCandyWars.Compat.Raven;

[HarmonyPatch(typeof(Thing), nameof(Thing.Ingested))]
internal static class RavenSweetMoodPatch
{
    [HarmonyPrepare]
    static bool Prepare() => RavenCompatUtility.IsRavenActive;

    [HarmonyPostfix]
    static void Postfix(Thing __instance, Pawn ingester, float __result)
    {
        if (ingester == null || ingester.Dead || !(__result > 0f) ||
            !RavenCompatUtility.IsRavenPawn(ingester) || !RavenCompatUtility.IsSweetFood(__instance))
            return;

        var thoughtDef = DefDatabase<ThoughtDef>.GetNamedSilentFail("MCW_Raven_MintCoolingMood");
        if (thoughtDef != null)
            ingester.needs?.mood?.thoughts?.memories?.TryGainMemory(thoughtDef);
    }
}
