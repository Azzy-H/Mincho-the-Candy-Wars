using MinchoCandyWars.StellarisEvent;
using RimWorld;
using Verse;

namespace MinchoCandyWars.Compat.Raven;

public enum RavenCoolingReward { None = 0, SupplyPack = 1, WeddingDress = 2 }
public enum GoodwillResult { None = 0, Applied = 1, AtCap = 2, Fallback = 3 }

public sealed class RavenDeliveryRequirement
{
    [LoadAlias("defName")]
    public string thingDefName = "";
    public int count;
}

public sealed class RavenSupplyEntry
{
    [LoadAlias("defName")]
    public string thingDefName = "";
    public int count;
}

// Keep optional content as names so a missing or renamed third-party Def never enters cross-ref resolution.
public sealed class RavenCompatConfigDef : Def
{
    public string packageId = "ZuoYao.RavenRace";
    public List<string> factionDefNames = ["Fusang_Hidden", "Raven_PlayerFaction"];
    public List<string> diplomacyFactionDefNames = ["Fusang_Hidden"];
    public List<string> raceDefNames = ["Raven_Race"];
    public List<string> xenotypeDefNames = ["RavenRace_Xenotype"];
    public List<string> geneDefNames = ["RavenRace_Gene_Identifier"];
    public List<string> sweetCategoryDefNames = ["Mincho_IceCream"];
    public List<string> sweetFoodDefNames =
    [
        "Mincho_Mintchoco", "Mincho_BluePolarBear", "Mincho_PinkFallInLove",
        "Mincho_MintchocoHalfGallon", "Mincho_BluePolarBearHalfGallon",
        "Mincho_PinkFallInLoveHalfGallon", "MCW_CocoaMilkTea"
    ];
    public bool allowIngredientMatch = false;
    public float coolingMinEndgameProgress = 3f;
    public float skiMinEndgameProgress = 1f;
    public List<RavenDeliveryRequirement> deliveryRequirements =
    [
        new() { thingDefName = "Mincho_Mintchoco", count = 12 },
        new() { thingDefName = "MCW_CocoaMilkTea", count = 6 }
    ];
    public List<string> highTierStuffDefNames = ["Raven_CoronaSteel", "Raven_DarkfeatherSteel"];
    public string weddingDressDefName = "Mincho_WeddingKnightlyDress";
    public string weddingMetalCategoryDefName = "Metallic";
    public List<string> fallbackWeddingStuffDefNames = ["Plasteel", "Steel"];
    public List<RavenSupplyEntry> highTierSupplyPack =
    [
        new() { thingDefName = "Raven_CoronaSteel", count = 30 },
        new() { thingDefName = "Raven_DarkfeatherSteel", count = 30 },
        new() { thingDefName = "Raven_GoldenFeather", count = 4 },
        new() { thingDefName = "Raven_Item_HighConcentrationRavenCrystal", count = 2 },
        new() { thingDefName = "Raven_DarkSunLens", count = 1 },
        new() { thingDefName = "Raven_EmberBlood", count = 2 }
    ];
    public List<RavenSupplyEntry> fallbackSupplyPack =
    [
        new() { thingDefName = "Plasteel", count = 60 },
        new() { thingDefName = "ComponentSpacer", count = 2 }
    ];
    public string snowglobeDefName = "MCW_RavenSkiSnowglobe";
    public string skiEventDefName = "MCW_Event_RavenIceCreamSki";
    public string coolingEventDefName = "MCW_Event_RavenCoolingTrade";
    public string skiLetterDefName = "MCW_Raven_SkiObservationLetter";
    [LoadAlias("ravenGoodwillDelta")] public int ravenGoodwillGain = 35;
    [LoadAlias("allianceFriendshipDelta")] public int allianceFriendshipGain = 10;
    [LoadAlias("allianceFallbackBonus")] public int fallbackAllianceFriendshipGain = 10;
}

[StaticConstructorOnStartup]
public static class RavenCompatUtility
{
    public static bool IsRavenActive { get; } =
        ModLister.GetActiveModWithIdentifier("zuoyao.ravenrace", ignorePostfix: true) != null;

    static RavenCompatUtility()
    {
        if (IsRavenActive) LongEventHandler.ExecuteWhenFinished(RefreshDefCache);
    }

    private static RavenCompatConfigDef? config;
    public static RavenCompatConfigDef? Config => !IsRavenActive ? null :
        config ??= DefDatabase<RavenCompatConfigDef>.GetNamedSilentFail("MCW_RavenCompatConfig")
                   ?? DefDatabase<RavenCompatConfigDef>.AllDefsListForReading.FirstOrDefault();

    public static float EndgameProgress =>
        StellarisEventFlagManager.GetFlag("MCW_EndgameProgress")?.floatValue ?? 0f;
    public static ThingDef? DeliveryFoodDef => TryGetDeliveryRequirements(out var items) ? items[0].Def : null;
    public static int DeliveryCount => TryGetDeliveryRequirements(out var items) ? items[0].Count : 0;
    public static ThingDef? SnowglobeDef => Lookup<ThingDef>(Config?.snowglobeDefName ?? "MCW_RavenSkiSnowglobe");
    public static ThingDef? WeddingDressDef => Lookup<ThingDef>(Config?.weddingDressDefName);

    internal static T? Lookup<T>(string? name) where T : Def =>
        string.IsNullOrWhiteSpace(name) ? null : DefDatabase<T>.GetNamedSilentFail(name);

    private static HashSet<T> Resolve<T>(List<string>? names) where T : Def =>
        (names ?? []).Select(Lookup<T>).OfType<T>().ToHashSet();

    private sealed class Identities(RavenCompatConfigDef c)
    {
        internal readonly HashSet<ThingDef> Races = Resolve<ThingDef>(c.raceDefNames);
        internal readonly HashSet<XenotypeDef> Xenotypes = Resolve<XenotypeDef>(c.xenotypeDefNames);
        internal readonly HashSet<GeneDef> Genes = Resolve<GeneDef>(c.geneDefNames);
        internal readonly HashSet<FactionDef> Factions = Resolve<FactionDef>(c.factionDefNames);
        internal readonly HashSet<ThingDef> Foods = Resolve<ThingDef>(c.sweetFoodDefNames);
        internal readonly HashSet<ThingCategoryDef> Categories = Resolve<ThingCategoryDef>(c.sweetCategoryDefNames);
    }

    private static Identities? identities;
    private static Identities? Ids => identities ??= Config is { } c ? new Identities(c) : null;

    public static void RefreshDefCache()
    {
        config = null;
        identities = null;
    }

    public static bool IsRavenPawn(Pawn? pawn)
    {
        if (pawn?.RaceProps?.Humanlike != true || Ids is not { } ids) return false;
        if (ids.Races.Contains(pawn.def)) return true;
        return ModsConfig.BiotechActive && pawn.genes is { } genes &&
               (ids.Xenotypes.Contains(genes.Xenotype) || ids.Genes.Any(genes.HasActiveGene));
    }

    public static bool IsRavenFaction(Faction? faction) =>
        faction?.def != null && Ids?.Factions.Contains(faction.def) == true;

    public static bool IsSweetFood(Thing? food) =>
        food != null && (IsSweetFoodDef(food.def) ||
            (Config?.allowIngredientMatch == true &&
             food.TryGetComp<CompIngredients>()?.ingredients?.Any(IsSweetFoodDef) == true));

    public static bool IsSweetFoodDef(ThingDef? def) =>
        def != null && Ids is { } ids && (ids.Foods.Contains(def) || ids.Categories.Any(def.IsWithinCategory));

    private static bool IsMetal(ThingDef? stuff, StuffCategoryDef? category) =>
        category != null && stuff?.IsStuff == true && stuff.stuffProps?.categories?.Contains(category) == true;

    public static bool IsHighTierStuff(ThingDef? def) =>
        def != null && Config is { } c && c.highTierStuffDefNames?.Contains(def.defName) == true &&
        IsMetal(def, Lookup<StuffCategoryDef>(c.weddingMetalCategoryDefName));

    public static bool CanUseStuffFor(ThingDef? product, ThingDef? stuff) =>
        product?.MadeFromStuff == true && stuff?.IsStuff == true &&
        stuff.stuffProps?.categories is { } categories &&
        product.stuffCategories?.Any(c => c != null && categories.Contains(c)) == true &&
        stuff.stuffProps.CanMake(product);

    public static bool ResolveBestWeddingDressStuff(out ThingDef? dressDef, out ThingDef? stuffDef, out bool isRavenMetal)
    {
        dressDef = WeddingDressDef;
        stuffDef = ResolveBestWeddingDressStuff(dressDef, out isRavenMetal);
        return stuffDef != null;
    }

    public static ThingDef? ResolveBestWeddingDressStuff(ThingDef? dress, out bool isRavenMetal)
    {
        isRavenMetal = false;
        if (Config is not { } c || dress?.MadeFromStuff != true ||
            Lookup<StuffCategoryDef>(c.weddingMetalCategoryDefName) is not { } metal ||
            dress.stuffCategories?.Contains(metal) != true) return null;

        bool Valid(ThingDef? stuff) => IsMetal(stuff, metal) && CanUseStuffFor(dress, stuff);
        var chosen = (c.highTierStuffDefNames ?? []).Concat(c.fallbackWeddingStuffDefNames ?? [])
            .Select(Lookup<ThingDef>).FirstOrDefault(Valid);
        if (chosen == null)
        {
            // DefaultStuffFor can call First() on an empty set for a patched product.
            try { chosen = GenStuff.DefaultStuffFor(dress); }
            catch (InvalidOperationException) { return null; }
            if (!Valid(chosen)) return null;
        }
        isRavenMetal = IsHighTierStuff(chosen);
        return chosen;
    }

    public static bool TryGetDeliveryRequirements(out IReadOnlyList<(ThingDef Def, int Count)> requirements)
    {
        requirements = [];
        if (Config?.deliveryRequirements is not { Count: > 0 } entries) return false;
        var totals = new Dictionary<ThingDef, int>();
        foreach (var entry in entries)
        {
            if (entry is not { count: > 0 } || Lookup<ThingDef>(entry.thingDefName) is not { } def) return false;
            int previous = totals.GetValueOrDefault(def);
            if (previous > int.MaxValue - entry.count) return false;
            totals[def] = previous + entry.count;
        }
        requirements = totals.Select(p => (p.Key, p.Value)).ToArray();
        return true;
    }

    public static IReadOnlyList<(ThingDef Def, int Count)> ResolveHighTierSupplyPack(out bool usedFallback)
    {
        usedFallback = false;
        if (Config is not { } c) return [];
        var totals = new Dictionary<ThingDef, int>();
        void Collect(List<RavenSupplyEntry>? entries)
        {
            foreach (var entry in entries ?? [])
            {
                if (entry is not { count: > 0 } ||
                    Lookup<ThingDef>(entry.thingDefName) is not { category: ThingCategory.Item, stackLimit: > 0 } def ||
                    def.MadeFromStuff || def.thingClass == null || def.thingClass.IsAbstract) continue;
                int previous = totals.GetValueOrDefault(def);
                if (previous <= int.MaxValue - entry.count) totals[def] = previous + entry.count;
            }
        }
        Collect(c.highTierSupplyPack);
        if (totals.Count == 0)
        {
            usedFallback = true;
            Collect(c.fallbackSupplyPack);
        }
        return totals.Select(p => (p.Key, p.Value)).ToArray();
    }

    public static GoodwillResult TryAffectRavenGoodwill(int requestedDelta, out int actualDelta)
    {
        TryAffectRavenGoodwill(requestedDelta, out var result, out actualDelta);
        return result;
    }

    public static bool TryAffectRavenGoodwill(int delta, out GoodwillResult result, out int actualDelta)
    {
        result = GoodwillResult.Fallback;
        actualDelta = 0;
        if (Config?.diplomacyFactionDefNames is not { } names || Current.Game == null ||
            Faction.OfPlayer is not { } player || Find.FactionManager is not { } manager) return false;

        foreach (string name in names)
        {
            if (Lookup<FactionDef>(name) is not { } def || def.permanentEnemy) continue;
            var faction = manager.AllFactionsListForReading
                .Where(f => f != null && f.def == def && !f.IsPlayer && !f.Hidden && !f.temporary &&
                            !f.defeated && f.HasGoodwill && f.RelationWith(player, allowNull: true) != null &&
                            player.RelationWith(f, allowNull: true) != null)
                .MinBy(f => f.loadID);
            if (faction == null) continue;
            int before = faction.PlayerGoodwill;
            if (before >= 100)
            {
                result = GoodwillResult.AtCap;
                return true;
            }
            bool applied;
            try
            {
                applied = faction.TryAffectGoodwillWith(player, delta, canSendMessage: false, canSendHostilityLetter: false);
            }
            catch (Exception ex)
            {
                // A modded notification may throw after changing the actual relation.
                applied = faction.PlayerGoodwill > before;
                Log.Warning($"[MCW Raven] Goodwill with {name}: {ex}");
            }
            actualDelta = faction.PlayerGoodwill - before;
            result = applied ? GoodwillResult.Applied : GoodwillResult.Fallback;
            return applied;
        }
        return false;
    }
}
