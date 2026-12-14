using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace MinchoCandyWars.Buildings.Defense;

public class CompProperties_DevilstrandFireproof : CompProperties
{
    public int clothCost = 10;
    public int workTicks = 300;
    public bool preserveBaseFlameScaling;
    public string upgradedTexPath = "";
    public CompProperties_DevilstrandFireproof() => compClass = typeof(CompDevilstrandFireproof);
}

public class CompDevilstrandFireproof : ThingComp
{
    private bool upgradeRequested;
    private bool upgraded;
    private int deliveredCloth;
    private int workDone;
    private Graphic? upgradedGraphic;
    public CompProperties_DevilstrandFireproof Props => (CompProperties_DevilstrandFireproof)props;
    public bool Upgraded => upgraded;
    internal static ThingDef ClothDef => DefDatabase<ThingDef>.GetNamed("DevilstrandCloth");
    public bool Requested => upgradeRequested && !upgraded;
    public int ClothNeeded => Math.Max(0, Props.clothCost - deliveredCloth);
    public bool CanWork => Requested && parent.Spawned && !parent.Destroyed && parent.Faction == Faction.OfPlayer;
    public float Progress => (float)workDone / Props.workTicks;

    public void RequestUpgrade() { if (!upgraded) upgradeRequested = true; }

    public void CancelUpgrade()
    {
        if (!Requested) return;
        upgradeRequested = false;
        workDone = 0;
        int refund = deliveredCloth;
        deliveredCloth = 0;
        Refund(refund, parent.Map);
    }

    public int Deliver(Thing carried)
    {
        if (!CanWork || carried.def != ClothDef) return 0;
        int count = Math.Min(carried.stackCount, ClothNeeded);
        if (count <= 0) return 0;
        carried.SplitOff(count).Destroy();
        deliveredCloth += count;
        return count;
    }

    public void WorkTick()
    {
        if (!CanWork || ClothNeeded != 0) return;
        workDone++;
        if (workDone < Props.workTicks) return;
        upgraded = true;
        upgradeRequested = false;
        parent.GetAttachment(ThingDefOf.Fire)?.Destroy();
        RefreshGraphic();
    }

    private void RefreshGraphic()
    {
        upgradedGraphic = null;
        StatDefOf.Flammability.Worker.ClearCacheForThing(parent);
        if (parent.Spawned)
            parent.Map.mapDrawer.MapMeshDirty(parent.Position, MapMeshFlagDefOf.Things, true, true);
    }

    public Graphic UpgradedGraphic
    {
        get
        {
            if (upgradedGraphic == null)
            {
                var data = new GraphicData();
                data.CopyFrom(parent.def.graphicData);
                data.texPath = Props.upgradedTexPath;
                upgradedGraphic = data.GraphicColoredFor(parent);
            }
            return upgradedGraphic;
        }
    }

    public override void PostSpawnSetup(bool respawningAfterLoad) => RefreshGraphic();

    public override void PostPreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
    {
        absorbed = false;
        if (upgraded && (dinfo.Def == DamageDefOf.Flame || dinfo.Def.defName == "Burn" ||
                         dinfo.Def.hediff?.defName == "Burn"))
        {
            float factor = 0.4f;
            // The vanilla damage worker also multiplies flame damage by max(0.05, flammability).
            // Retain the original building scale so the final HP loss is 40% after fireproofing.
            if (Props.preserveBaseFlameScaling && dinfo.Def.scaleDamageToBuildingsBasedOnFlammability)
                factor *= Mathf.Max(0.05f, parent.def.GetStatValueAbstract(StatDefOf.Flammability)) / 0.05f;
            dinfo.SetAmount(dinfo.Amount * factor);
        }
    }

    public override void PostDestroy(DestroyMode mode, Map previousMap)
    {
        if (mode != DestroyMode.Deconstruct || previousMap == null) return;
        int refund = upgraded ? GenMath.RoundRandom(Props.clothCost * 0.5f) : deliveredCloth;
        deliveredCloth = 0;
        upgraded = false;
        upgradeRequested = false;
        workDone = 0;
        Refund(refund, previousMap);
    }

    private void Refund(int count, Map? map)
    {
        if (count <= 0 || map == null) return;
        Thing cloth = ThingMaker.MakeThing(ClothDef);
        cloth.stackCount = count;
        GenPlace.TryPlaceThing(cloth, parent.Position, map, ThingPlaceMode.Near);
    }

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        if (!parent.Spawned || parent.Faction != Faction.OfPlayer || upgraded) yield break;
        yield return new Command_Action
        {
            defaultLabel = "MCW_FireproofOrder".Translate(),
            defaultDesc = "MCW_FireproofOrderDesc".Translate(Props.clothCost),
            icon = parent.def.uiIcon,
            action = () => ForSelected(false)
        };
        if (Requested)
            yield return new Command_Action
            {
                defaultLabel = "MCW_FireproofCancel".Translate(),
                defaultDesc = "MCW_FireproofCancelDesc".Translate(),
                icon = TexCommand.ClearPrioritizedWork,
                action = () => ForSelected(true)
            };
    }

    private void ForSelected(bool cancel)
    {
        // Explicitly iterate mixed selections; no per-command cost/state is shared.
        foreach (Thing thing in Find.Selector.SelectedObjects.OfType<Thing>().Append(parent).Distinct())
        {
            if (!thing.Spawned || thing.Faction != Faction.OfPlayer) continue;
            var comp = thing.TryGetComp<CompDevilstrandFireproof>();
            if (comp == null || comp.Upgraded) continue;
            if (cancel) comp.CancelUpgrade(); else comp.RequestUpgrade();
        }
    }

    public override string CompInspectStringExtra()
    {
        if (upgraded) return "MCW_FireproofInstalled".Translate();
        if (Requested)
        {
            int pct = Mathf.Clamp(Mathf.RoundToInt(workDone * 100f / Mathf.Max(1, Props.workTicks)), 0, 100);
            return "MCW_FireproofProgress".Translate(deliveredCloth, Props.clothCost, pct);
        }
        return "MCW_FireproofAvailable".Translate(Props.clothCost);
    }

    private static HashSet<ThingDef>? supportedDefs;
    private static int cachedDefCount = -1;

    internal static bool IsSupportedDef(ThingDef? def)
    {
        if (def == null) return false;
        var all = DefDatabase<ThingDef>.AllDefsListForReading;
        if (supportedDefs == null || cachedDefCount != all.Count)
        {
            var set = new HashSet<ThingDef>();
            for (int i = 0; i < all.Count; i++)
            {
                var comps = all[i].comps;
                if (comps == null) continue;
                for (int j = 0; j < comps.Count; j++)
                {
                    if (typeof(CompDevilstrandFireproof).IsAssignableFrom(comps[j].compClass))
                    {
                        set.Add(all[i]);
                        break;
                    }
                }
            }
            supportedDefs = set;
            cachedDefCount = all.Count;
        }
        return supportedDefs.Contains(def);
    }

    public override void PostExposeData()
    {
        Scribe_Values.Look(ref upgradeRequested, "upgradeRequested", false);
        Scribe_Values.Look(ref upgraded, "upgraded", false);
        Scribe_Values.Look(ref deliveredCloth, "deliveredCloth", 0);
        Scribe_Values.Look(ref workDone, "workDone", 0);
        if (Scribe.mode == LoadSaveMode.PostLoadInit) upgradedGraphic = null;
    }
}

[HarmonyPatch(typeof(Thing), nameof(Thing.Graphic), MethodType.Getter)]
internal static class DevilstrandBuildingGraphic
{
    private static void Postfix(Thing __instance, ref Graphic __result)
    {
        if (__instance == null || !CompDevilstrandFireproof.IsSupportedDef(__instance.def)) return;
        var comp = __instance.TryGetComp<CompDevilstrandFireproof>();
        if (comp?.Upgraded == true) __result = comp.UpgradedGraphic;
    }
}
