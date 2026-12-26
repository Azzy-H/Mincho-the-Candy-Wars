using System.Reflection;
using MinchoCandyWars.QuestStory;
using MinchoCandyWars.StellarisEvent;
using RimWorld;
using Verse;

namespace MinchoCandyWars.Compat.Raven;

public sealed class RavenEventAvailable : StellarisEventTrigger
{
    public string operation = "supply";

    public override bool CanTrigger() => operation switch
    {
        "supply" or "cooling" => RavenIceCreamQuest.IsAvailable(),
        "ski" => RavenSkiObservationEvent.IsAvailable(),
        _ => false
    };
}

public sealed class RavenEventAction : StellarisEventEffect
{
    public string operation = "open_supply";

    public override void Execute()
    {
        switch (operation)
        {
            case "open_supply" or "openCooling": RavenIceCreamQuest.TryOpen(); break;
            case "ski_record" or "skiRecord": RavenSkiObservationEvent.Resolve(archive: false); break;
            case "ski_archive" or "skiArchive": RavenSkiObservationEvent.Resolve(archive: true); break;
        }
    }
}

public static class RavenIceCreamQuest
{
    private const string Key = "MinchoCandyWars.Raven.Cooling.";
    private const string Portrait = "Events/Portraits/MCW_Qinxintang_Smile";
    private const string Background = "Events/tile_large_bg";
    private static int settling;

    // The effect receives no window argument. Bind to the greeting's own console, even on a restored call.
    private const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
    private static readonly FieldInfo? Root = typeof(StellarisEventWindow).GetField("rootEvent", PrivateInstance);
    private static readonly FieldInfo? Console = typeof(StellarisEventWindow).GetField("contactConsole", PrivateInstance);

    public static bool IsAvailable() =>
        Current.Game != null && RavenCompatUtility.Config is { } config &&
        RavenCompatUtility.EndgameProgress >= Math.Max(3f, config.coolingMinEndgameProgress) &&
        Story.Current?.Raven is { CoolingDelivered: false, CoolingSettlement: null };

    public static bool TryOpen()
    {
        if (!IsAvailable()) return false;
        var window = Find.WindowStack.Windows.OfType<StellarisEventWindow>()
            .LastOrDefault(w => Root?.GetValue(w) is StellarisEventDef root && root == MCW_EventDefOf.MCW_Event_AllianceGreeting);
        if (window == null) return false;
        var console = Console?.GetValue(window) as Building;
        new Conversation(window, console?.Map ?? Find.CurrentMap, Story.Current.Raven).Offer();
        return true;
    }

    private static string FormatItems(IEnumerable<(ThingDef Def, int Count)> items) =>
        string.Join(" + ", items.Select(i => (Key + "ItemFormat").Translate(i.Def.LabelCap, i.Count).RawText));

    private static string Reply(RavenCoolingSettlement receipt)
    {
        string thanks = receipt.Reward switch
        {
            RavenCoolingReward.SupplyPack => (Key + (receipt.SupplyFallback ? "Reply.AFallback" : "Reply.A")).Translate().RawText,
            _ when receipt.IsRavenMetal => (Key + "Reply.B1").Translate(receipt.StuffLabel ?? "").RawText,
            _ => (Key + "Reply.B2").Translate().RawText
        };
        int gain = (receipt.AllianceAfter ?? 0) - (receipt.AllianceBefore ?? 0);
        string diplomacy = receipt.DiplomacyResult switch
        {
            GoodwillResult.Applied => (Key + "Reply.Diplomacy").Translate(receipt.RavenDelta, gain).RawText,
            GoodwillResult.AtCap => (Key + "Reply.DiplomacyAtCap").Translate(gain).RawText,
            _ => (Key + "Reply.DiplomacyFallback").Translate(gain).RawText
        };
        return thanks + "\n\n" + diplomacy;
    }

    private sealed class Conversation(StellarisEventWindow window, Map? map, RavenSaveState state)
    {
        private static string Title => (Key + "Title").Translate().RawText;
        private static string ReturnLabel => "MinchoCandyWars.Chat.ReturnAlliance".Translate().RawText;
        private bool CurrentCall => IsAvailable() && Story.Current.Raven == state &&
            Find.WindowStack.Windows.Contains(window);

        public void Offer()
        {
            if (!CurrentCall) return;
            if (!RavenCompatUtility.TryGetDeliveryRequirements(out var requirements))
            {
                Error("RewardUnavailable");
                return;
            }
            window.ShowConversation(Title, (Key + "Body").Translate(FormatItems(requirements)).RawText, Portrait,
            [
                ((Key + "OptionA").Translate().RawText, () => Preview(RavenCoolingReward.SupplyPack, requirements)),
                ((Key + "OptionB").Translate().RawText, () => Preview(RavenCoolingReward.WeddingDress, requirements)),
                ((Key + "Later").Translate().RawText, window.ReturnToEvent)
            ], Background);
        }

        private void Error(string reason, string? missing = null)
        {
            string message = missing == null ? (Key + reason).Translate().RawText :
                (Key + reason).Translate(missing).RawText;
            window.ShowConversation(Title, message, Portrait,
                [("MinchoCandyWars.Chat.Back".Translate().RawText, Offer), (ReturnLabel, window.ReturnToEvent)], Background);
        }

        private bool CheckStock(IReadOnlyList<(ThingDef Def, int Count)> requirements, out List<Withdrawal> plan)
        {
            plan = [];
            if (map == null || !Find.Maps.Contains(map) || !map.IsPlayerHome)
            {
                Error("NoDropSite");
                return false;
            }
            var missing = new List<(ThingDef, int)>();
            foreach (var (def, count) in requirements)
            {
                int left = count;
                foreach (var item in map.listerThings.ThingsOfDef(def).Where(Eligible).OrderBy(t => t.thingIDNumber))
                {
                    int take = Math.Min(item.stackCount, left);
                    plan.Add(new Withdrawal(item, take, item.Position));
                    left -= take;
                    if (left == 0) break;
                }
                if (left > 0) missing.Add((def, left));
            }
            if (missing.Count == 0) return true;
            Error("NeedStock", FormatItems(missing));
            return false;
        }

        private bool Eligible(Thing item) => item.Map == map && item.stackCount > 0 &&
            Gifts.Eligible(item) && !map!.reservationManager.IsReserved(item);

        private void Preview(RavenCoolingReward reward, IReadOnlyList<(ThingDef Def, int Count)> requirements)
        {
            if (!CurrentCall || !CheckStock(requirements, out _)) return;
            string option = (Key + (reward == RavenCoolingReward.SupplyPack ? "OptionA" : "OptionB")).Translate().RawText;
            string text = (Key + "Confirm").Translate(FormatItems(requirements), map!.Parent.LabelCap, option).RawText;
            window.ShowConversation(Title, text, Portrait,
                [("Yes".Translate().RawText, () => Confirm(reward, requirements)),
                 ("MinchoCandyWars.Chat.Back".Translate().RawText, Offer)], Background);
        }

        private void Confirm(RavenCoolingReward reward, IReadOnlyList<(ThingDef Def, int Count)> preview)
        {
            if (Interlocked.CompareExchange(ref settling, 1, 0) != 0) return;
            try
            {
                if (!CurrentCall) return;
                if (!RavenCompatUtility.TryGetDeliveryRequirements(out var requirements) || !requirements.SequenceEqual(preview))
                {
                    Offer();
                    return;
                }
                if (!CheckStock(requirements, out var plan)) return;
                if (!TryDropSpot(map!, out var spot))
                {
                    Error("NoDropSite");
                    return;
                }
                var receipt = new RavenCoolingSettlement { Reward = reward };
                if (!TryPlanReward(receipt, out var package))
                {
                    Error("RewardUnavailable");
                    return;
                }
                if (plan.Any(p => !Eligible(p.Source) || p.Source.stackCount < p.Count || p.Source.Position != p.Position))
                {
                    Offer();
                    return;
                }
                if (!Dispatch(state, receipt, package, map!, spot, plan))
                {
                    Error("NoDropSite");
                    return;
                }
                Settle(state, receipt);
                window.ShowConversation((Key + "Reply.Title").Translate().RawText, Reply(receipt), Portrait,
                    [(ReturnLabel, window.ReturnToEvent)], Background);
            }
            catch (Exception ex)
            {
                Log.Warning($"[MCW Raven] Cooling delivery: {ex}");
                if (state.CoolingSettlement == null) Error("RewardUnavailable");
                else window.ReturnToEvent();
            }
            finally { Volatile.Write(ref settling, 0); }
        }
    }

    private readonly record struct Withdrawal(Thing Source, int Count, IntVec3 Position);
    private readonly record struct RewardPackage(ThingDef Globe, ThingDef? Dress, ThingDef? Stuff,
        IReadOnlyList<(ThingDef Def, int Count)> Supplies);

    private static bool TryDropSpot(Map map, out IntVec3 spot)
    {
        spot = DropCellFinder.TradeDropSpot(map);
        var center = spot.IsValid && spot.InBounds(map) ? spot : map.Center;
        if (DropCellFinder.IsGoodDropSpot(center, map, allowFogged: false, canRoofPunch: false, allowIndoors: false))
        {
            spot = center;
            return true;
        }
        return DropCellFinder.TryFindDropSpotNear(center, map, out spot, allowFogged: false,
            canRoofPunch: false, allowIndoors: false) && spot.IsValid && spot.InBounds(map) && !spot.Fogged(map);
    }

    private static bool TryPlanReward(RavenCoolingSettlement receipt, out RewardPackage package)
    {
        package = default;
        if (RavenCompatUtility.SnowglobeDef is not { MadeFromStuff: false, stackLimit: > 0 } globe ||
            (!globe.Minifiable && globe.category != ThingCategory.Item)) return false;
        if (receipt.Reward == RavenCoolingReward.SupplyPack)
        {
            var supplies = RavenCompatUtility.ResolveHighTierSupplyPack(out bool fallback);
            if (supplies.Count == 0) return false;
            receipt.SupplyFallback = fallback;
            package = new RewardPackage(globe, null, null, supplies);
            return true;
        }
        if (receipt.Reward != RavenCoolingReward.WeddingDress ||
            !RavenCompatUtility.ResolveBestWeddingDressStuff(out var dress, out var stuff, out _) ||
            dress == null || !dress.IsApparel || !dress.HasComp<CompQuality>()) return false;
        package = new RewardPackage(globe, dress, stuff, []);
        return true;
    }

    private static void MakePayload(RewardPackage package, RavenCoolingSettlement receipt, List<Thing> payload)
    {
        if (package.Dress is { } dressDef)
        {
            if (!RavenCompatUtility.CanUseStuffFor(dressDef, package.Stuff))
                throw new InvalidOperationException("Invalid wedding dress material.");
            var dress = ThingMaker.MakeThing(dressDef, package.Stuff);
            payload.Add(dress);
            var quality = Rand.Bool ? QualityCategory.Excellent : QualityCategory.Masterwork;
            dress.TryGetComp<CompQuality>()?.SetQuality(quality, ArtGenerationContext.Outsider);
            if (dress.Stuff != package.Stuff || !dress.TryGetQuality(out var actual) || actual != quality)
                throw new InvalidOperationException("Unexpected wedding dress material or quality.");
            receipt.IsRavenMetal = RavenCompatUtility.IsHighTierStuff(dress.Stuff);
            receipt.StuffLabel = dress.Stuff.LabelCap.RawText;
        }
        foreach (var (def, count) in package.Supplies)
        {
            for (int left = count; left > 0;)
            {
                var item = ThingMaker.MakeThing(def);
                item.stackCount = Math.Min(left, def.stackLimit);
                left -= item.stackCount;
                payload.Add(item);
            }
        }
        var globe = ThingMaker.MakeThing(package.Globe);
        payload.Add(package.Globe.Minifiable ? globe.MakeMinified() : globe);
    }

    private static bool Dispatch(RavenSaveState state, RavenCoolingSettlement receipt, RewardPackage package,
        Map map, IntVec3 spot, List<Withdrawal> plan)
    {
        var held = new List<(Withdrawal Entry, Thing Part)>(plan.Count);
        var payload = new List<Thing>();
        try
        {
            // Keep the actual stacks (freshness, quality, HP) until the entire payload has changed hands.
            foreach (var entry in plan)
            {
                var part = entry.Source.SplitOff(entry.Count);
                held.Add((entry, part));
                if (part.Spawned || part.stackCount != entry.Count)
                    throw new InvalidOperationException("Failed to withdraw the requested stack.");
            }
            MakePayload(package, receipt, payload);
            try
            {
                DropPodUtility.DropThingsNear(spot, map, payload, openDelay: 110, canInstaDropDuringInit: false,
                    leaveSlag: false, canRoofPunch: false, forbid: false, allowFogged: false, faction: Faction.OfPlayer);
            }
            catch (Exception ex)
            {
                // DropThingsNear returns void and can throw after one or more owners have accepted items.
                Log.Warning($"[MCW Raven] Checking payload after interrupted drop: {ex}");
            }
            if (!payload.Any(t => t.Spawned || t.holdingOwner != null)) return false;

            // Once any pod owns cargo the transaction cannot be started again. Place only unsent items.
            state.CoolingSettlement = receipt;
            for (int i = 0; i < payload.Count; i++)
            {
                var item = payload[i];
                if (item.Spawned || item.holdingOwner != null || item.Destroyed) continue;
                if (GenPlace.TryPlaceThing(item, spot, map, ThingPlaceMode.Near, out var placed))
                    payload[i] = placed;
            }
            receipt.DropConfirmed = payload.All(t => t.Spawned || t.holdingOwner != null);
            if (!receipt.DropConfirmed)
                throw new InvalidOperationException("Incomplete drop. Delivery locked to prevent duplicate cargo.");
            return true;
        }
        finally
        {
            if (state.CoolingSettlement == receipt)
            {
                foreach (var (_, part) in held) part.Destroy();
            }
            else
            {
                foreach (var (entry, part) in held.AsEnumerable().Reverse())
                {
                    if (part.Spawned || part.Destroyed) continue;
                    if (entry.Source.Spawned && entry.Source.TryAbsorbStack(part, respectStackLimit: true)) continue;
                    if (!GenPlace.TryPlaceThing(part, entry.Position, map, ThingPlaceMode.Direct))
                        GenPlace.TryPlaceThing(part, entry.Position, map, ThingPlaceMode.Near);
                }
                foreach (var item in payload)
                    if (!item.Destroyed && !item.Spawned && item.holdingOwner == null) item.Destroy();
            }
        }
    }

    private static void Settle(RavenSaveState state, RavenCoolingSettlement receipt)
    {
        if (state.CoolingDelivered || !receipt.DropConfirmed || state.CoolingSettlement != receipt) return;
        var config = RavenCompatUtility.Config;
        if (receipt.DiplomacyResult is null or GoodwillResult.None)
        {
            RavenCompatUtility.TryAffectRavenGoodwill(config?.ravenGoodwillGain ?? 35, out var result, out int delta);
            receipt.RavenDelta = delta;
            receipt.DiplomacyResult = result;
        }
        if (!receipt.AllianceAfter.HasValue)
        {
            int before = receipt.AllianceBefore ??= Relations.Number;
            int bonus = receipt.DiplomacyResult == GoodwillResult.Fallback ? config?.fallbackAllianceFriendshipGain ?? 10 : 0;
            int target = receipt.AllianceTarget ??= (int)Math.Clamp((long)before +
                (config?.allianceFriendshipGain ?? 10) + bonus, 0L, 100L);
            int current = Relations.Number;
            if (current == before) Relations.Adjust(target - before);
            else if (current != target)
                throw new InvalidOperationException("Alliance friendship changed during settlement.");
            receipt.AllianceAfter = Relations.Number;
        }
        state.CoolingDelivered = true;
    }

    public static void TryResumePendingSettlement()
    {
        if (Current.Game == null || Story.Current?.Raven is not
            { CoolingDelivered: false, CoolingSettlement: { DropConfirmed: true } receipt } state ||
            Interlocked.CompareExchange(ref settling, 1, 0) != 0) return;
        try { Settle(state, receipt); }
        catch (Exception ex) { Log.Warning($"[MCW Raven] Pending cooling settlement: {ex}"); }
        finally { Volatile.Write(ref settling, 0); }
    }
}
