using System;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MinchoCandyWars.Review;

/// <summary>
/// Keeps Mincho names compatible with RimWorld 1.7's name dialog.
/// Older generated Mincho pawns can contain a NameTriple whose first and
/// last pieces are empty while nick contains the visible candy name.
/// </summary>
public static class NameCompatibility
{
    public static bool IsMinchoPawn(Pawn pawn)
    {
        if (pawn?.def == null) return false;

        ThingDef def = pawn.def;
        return def == MCW_ThingDefOf.Mincho_ThingDef
            || def == MCW_ThingDefOf.MCW_MinchoSlime
            || def.defName.StartsWith("MCW_Mech_", StringComparison.Ordinal);
    }

    public static void NormalizePawnName(Pawn pawn)
    {
        if (!IsMinchoPawn(pawn) || pawn.Name is not NameTriple triple || triple.IsValid) return;

        string nickname = triple.Nick?.Trim();
        if (!nickname.NullOrEmpty()) pawn.Name = new NameSingle(nickname);
    }

    public static Name NormalizeGeneratedName(Pawn pawn, Name name)
    {
        if (!IsMinchoPawn(pawn) || name is not NameTriple triple || triple.IsValid) return name;

        string nickname = triple.Nick?.Trim();
        return nickname.NullOrEmpty() ? name : new NameSingle(nickname);
    }
}

[HarmonyPatch(typeof(PawnBioAndNameGenerator), nameof(PawnBioAndNameGenerator.GeneratePawnName))]
public static class NormalizeGeneratedMinchoName
{
    public static void Postfix(Pawn pawn, ref Name __result)
    {
        __result = NameCompatibility.NormalizeGeneratedName(pawn, __result);
    }
}

[HarmonyPatch]
public static class NormalizeLegacyMinchoNameBeforeDialog
{
    public static System.Reflection.MethodBase TargetMethod()
    {
        return AccessTools.Constructor(typeof(Dialog_NamePawn), new[]
        {
            typeof(Pawn),
            typeof(NameFilter),
            typeof(NameFilter),
            typeof(System.Collections.Generic.Dictionary<NameFilter, System.Collections.Generic.List<string>>),
            typeof(string),
            typeof(string),
            typeof(string),
            typeof(string)
        });
    }

    public static void Prefix(Pawn pawn)
    {
        NameCompatibility.NormalizePawnName(pawn);
    }
}
