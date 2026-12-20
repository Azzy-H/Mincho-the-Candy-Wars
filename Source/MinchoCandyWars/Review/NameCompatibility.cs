using HarmonyLib;
using RimWorld;
using Verse;

namespace MinchoCandyWars.Review;

public static class NameCompatibility
{
    public static bool IsHumanlikeMincho(Pawn? pawn) =>
        pawn?.def != null && pawn.def == MCW_ThingDefOf.Mincho_ThingDef && pawn.RaceProps?.Humanlike == true;

    public static NameTriple BuildCandyNameTriple(string candyName, string? forcedLastName = null)
    {
        string first = string.IsNullOrWhiteSpace(candyName) ? "Mincho" : candyName.Trim();
        string? last = forcedLastName?.Trim();
        if (string.IsNullOrEmpty(last) && LanguageDatabase.activeLanguage != null &&
            "MinchoCandyWars.Name.MinchoSurname".TryTranslate(out var translated))
            last = translated.RawText?.Trim();
        return new NameTriple(first, first, string.IsNullOrEmpty(last) ? "Mincho" : last);
    }

    public static void NormalizePawnName(Pawn pawn, string? forcedLastName = null)
    {
        if (!IsHumanlikeMincho(pawn)) return;
        var name = Normalize(pawn.Name, forcedLastName);
        if (!ReferenceEquals(name, pawn.Name)) pawn.Name = name;
    }

    internal static Name Normalize(Name name, string? forcedLastName)
    {
        switch (name)
        {
            case NameTriple triple when !triple.IsValid:
                // 没有显式昵称时 Nick 会对 First / Last 求哈希，残缺旧档可能含 null。
                var text = triple.NickSet ? triple.Nick : null;
                if (string.IsNullOrWhiteSpace(text)) text = triple.First;
                if (string.IsNullOrWhiteSpace(text)) text = triple.Last;
                return BuildCandyNameTriple(text, forcedLastName);
            case NameSingle single when !single.Numerical:
                return BuildCandyNameTriple(single.Name, forcedLastName);
            default:
                return name;
        }
    }
}

[HarmonyPatch(typeof(PawnBioAndNameGenerator), nameof(PawnBioAndNameGenerator.GeneratePawnName))]
public static class NormalizeGeneratedMinchoName
{
    [HarmonyPriority(Priority.First), HarmonyBefore("rimworld.rimpawnchinesename.patch")]
    public static void Postfix(Pawn pawn, string? forcedLastName, ref Name __result)
    {
        if (NameCompatibility.IsHumanlikeMincho(pawn))
            __result = NameCompatibility.Normalize(__result, forcedLastName);
    }
}

[HarmonyPatch(typeof(PawnBioAndNameGenerator), nameof(PawnBioAndNameGenerator.GiveAppropriateBioAndNameTo))]
public static class NormalizeMinchoBioName
{
    [HarmonyPriority(Priority.First), HarmonyBefore("rimworld.rimpawnchinesename.patch")]
    public static void Postfix(Pawn pawn, PawnGenerationRequest request) =>
        NameCompatibility.NormalizePawnName(pawn, request.FixedLastName);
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
