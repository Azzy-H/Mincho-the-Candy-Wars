using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace MinchoCandyWars;

public class CompProperties_MechaArmorUpgrade : CompProperties
{
    public CompProperties_MechaArmorUpgrade()
    {
        compClass = typeof(CompMechaArmorUpgrade);
    }
}

/// <summary>
/// 珉巧机械师服装芯片阶梯升级组件（Mk.I → Mk.II 信号芯片 → Mk.III 能量聚焦芯片 → Mk.IV 纳米结构芯片）。
/// </summary>
public class CompMechaArmorUpgrade : Verse.ThingComp
{
    public const int MaxTier = 3;

    private static readonly string[] ChipDefNames =
    {
        "SignalChip",
        "PowerfocusChip",
        "NanostructuringChip",
    };

    private static readonly string[] TierTags = { "Mk.I", "Mk.II", "Mk.III", "Mk.IV" };

    // 相对 Mk.I 基础值的额外性能加成（护甲与真空抗性保持原值不变）
    private static readonly float[] BonusBandwidth = { 0f, 4f, 8f, 12f };
    private static readonly float[] BonusMechWorkSpeed = { 0f, 0.08f, 0.16f, 0.25f };
    private static readonly float[] BonusMoveSpeed = { 0f, 0.25f, 0.55f, 0.85f };
    private static readonly float[] BonusGlobalWorkSpeed = { 0f, 0.02f, 0.04f, 0.06f };

    private int tier;

    public int Tier => Mathf.Clamp(tier, 0, MaxTier);
    public bool IsMaxTier => Tier >= MaxTier;
    public string TierLabel => TierTags[Tier];

    public void SetTier(int value)
    {
        tier = Mathf.Clamp(value, 0, MaxTier);
    }

    public ThingDef? NextChipDef
    {
        get
        {
            if (IsMaxTier || !ModsConfig.BiotechActive) return null;
            return DefDatabase<ThingDef>.GetNamedSilentFail(ChipDefNames[Tier]);
        }
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Values.Look(ref tier, "mcwMechaArmorTier", 0);
    }

    public override string TransformLabel(string label)
    {
        return Tier > 0 ? $"{label} ({TierLabel})" : label;
    }

    public override string CompInspectStringExtra()
    {
        var sb = new StringBuilder();
        sb.Append("MCW.MechaArmor.InspectTier".Translate(TierLabel));
        if (IsMaxTier)
        {
            sb.Append(" (").Append("MCW.MechaArmor.InspectMax".Translate()).Append(")");
        }
        else if (NextChipDef != null)
        {
            sb.Append('\n').Append("MCW.MechaArmor.InspectNextChip".Translate(NextChipDef.LabelCap, TierTags[Tier + 1]));
        }
        return sb.ToString();
    }

    public float GetEquippedOffsetBonus(StatDef stat)
    {
        int t = Tier;
        if (t <= 0 || stat == null) return 0f;
        if (stat == StatDefOf.MoveSpeed) return BonusMoveSpeed[t];
        if (stat == StatDefOf.WorkSpeedGlobal) return BonusGlobalWorkSpeed[t];
        if (ModsConfig.BiotechActive)
        {
            if (stat == StatDefOf.MechBandwidth) return BonusBandwidth[t];
            if (stat.defName == "WorkSpeedGlobalOffsetMech") return BonusMechWorkSpeed[t];
        }
        return 0f;
    }

    public bool TryUpgradeWithChip(Pawn pawn, Thing chip)
    {
        var required = NextChipDef;
        if (required == null || chip == null || chip.Destroyed || chip.def != required) return false;

        if (chip.stackCount > 1)
            chip.SplitOff(1).Destroy();
        else
            chip.Destroy();

        tier = Mathf.Clamp(tier + 1, 0, MaxTier);
        // 刷新机械师带宽缓存，使超载机械体与暂停的培育订单立即生效。
        pawn.mechanitor?.Notify_BandwidthChanged();

        if (pawn.Spawned && pawn.Map != null)
        {
            FleckMaker.ThrowMicroSparks(pawn.DrawPos, pawn.Map);
            SoundDefOf.MechanoidsWakeUp?.PlayOneShot(new TargetInfo(pawn.Position, pawn.Map));
        }

        Messages.Message(
            "MCW.MechaArmor.UpgradeComplete".Translate(pawn.LabelShortCap, parent.LabelNoCount, TierLabel),
            pawn,
            MessageTypeDefOf.PositiveEvent);

        return true;
    }

    public Thing? FindAvailableChipFor(Pawn pawn)
    {
        var chipDef = NextChipDef;
        if (chipDef == null || pawn == null) return null;

        if (pawn.inventory?.innerContainer != null)
        {
            for (int i = 0; i < pawn.inventory.innerContainer.Count; i++)
            {
                var item = pawn.inventory.innerContainer[i];
                if (item.def == chipDef) return item;
            }
        }

        if (!pawn.Spawned || pawn.Map == null) return null;

        return GenClosest.ClosestThingReachable(
            pawn.Position,
            pawn.Map,
            ThingRequest.ForDef(chipDef),
            PathEndMode.ClosestTouch,
            TraverseParms.For(pawn),
            validator: t => !t.IsForbidden(pawn) && pawn.CanReserve(t));
    }

    public override IEnumerable<Gizmo> CompGetWornGizmosExtra()
    {
        if (!ModsConfig.BiotechActive || IsMaxTier) yield break;
        if (parent is not Apparel apparel) yield break;
        var wearer = apparel.Wearer;
        if (wearer == null || !wearer.IsColonistPlayerControlled || wearer.Downed || wearer.Dead) yield break;

        var chipDef = NextChipDef;
        if (chipDef == null) yield break;

        var nextTierTag = TierTags[Tier + 1];
        var availableChip = FindAvailableChipFor(wearer);

        var cmd = new Command_Action
        {
            defaultLabel = "MCW.MechaArmor.GizmoLabel".Translate(nextTierTag),
            defaultDesc = "MCW.MechaArmor.GizmoDesc".Translate(chipDef.LabelCap, TierLabel, nextTierTag),
            icon = chipDef.uiIcon,
            action = () =>
            {
                var chip = FindAvailableChipFor(wearer);
                if (chip == null)
                {
                    Messages.Message("MCW.MechaArmor.NoChipFound".Translate(chipDef.LabelCap), wearer, MessageTypeDefOf.RejectInput, false);
                    return;
                }
                StartInsertChipJob(wearer, chip);
            }
        };

        if (availableChip == null)
        {
            cmd.Disable("MCW.MechaArmor.NeedChip".Translate(chipDef.LabelCap));
        }

        yield return cmd;
    }

    public void StartInsertChipJob(Pawn wearer, Thing chip)
    {
        var jobDef = DefDatabase<JobDef>.GetNamedSilentFail("MCW_InsertMechaChip");
        if (jobDef == null || wearer == null || chip == null) return;

        var job = JobMaker.MakeJob(jobDef, chip, parent);
        job.count = 1;
        wearer.jobs.TryTakeOrderedJob(job, JobTag.Misc);
    }

    public static CompMechaArmorUpgrade? GetWornUpgradeableArmor(Pawn? pawn)
    {
        if (pawn?.apparel?.WornApparel == null) return null;
        var list = pawn.apparel.WornApparel;
        for (int i = 0; i < list.Count; i++)
        {
            var comp = list[i].TryGetComp<CompMechaArmorUpgrade>();
            if (comp != null) return comp;
        }
        return null;
    }
}

public class JobDriver_InsertMechaChip : JobDriver
{
    private const int WorkDurationTicks = 180;

    private Thing Chip => job.targetA.Thing;
    private Apparel? Armor => job.targetB.Thing as Apparel;

    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        if (Chip == null) return false;
        if (Chip.ParentHolder == pawn.inventory) return true;
        return pawn.Reserve(Chip, job, 1, 1, null, errorOnFailed);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDestroyedOrNull(TargetIndex.A);
        this.FailOn(() => Armor == null || Armor.Wearer != pawn);

        var comp = Armor?.TryGetComp<CompMechaArmorUpgrade>();
        this.FailOn(() => comp == null || comp.NextChipDef == null || Chip.def != comp.NextChipDef);

        if (Chip != null && Chip.Spawned)
        {
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch)
                .FailOnForbidden(TargetIndex.A);
        }

        var install = Toils_General.Wait(WorkDurationTicks, TargetIndex.A)
            .WithProgressBarToilDelay(TargetIndex.A)
            .WithEffect(EffecterDefOf.ConstructMetal, TargetIndex.A);
        install.defaultCompleteMode = ToilCompleteMode.Delay;
        yield return install;

        var finish = Toils_General.Do(() =>
        {
            var armorComp = Armor?.TryGetComp<CompMechaArmorUpgrade>();
            armorComp?.TryUpgradeWithChip(pawn, Chip);
        });
        yield return finish;
    }
}

[HarmonyPatch(typeof(StatWorker), nameof(StatWorker.StatOffsetFromGear))]
internal static class Patch_MechaArmor_StatOffsetFromGear
{
    public static void Postfix(Thing gear, StatDef stat, ref float __result)
    {
        if (gear == null || stat == null) return;
        var comp = gear.TryGetComp<CompMechaArmorUpgrade>();
        if (comp == null || comp.Tier <= 0) return;

        __result += comp.GetEquippedOffsetBonus(stat);
    }
}

/// <summary>
/// 脱下已插芯片升级的机械师服装时，将额外芯片带宽计入原版断连警告计算，避免低估带宽损失。
/// </summary>
[HarmonyPatch(typeof(MechanitorUtility), nameof(MechanitorUtility.TryGetBandwidthLostFromDroppingThing))]
internal static class Patch_MechaArmor_BandwidthLostWarning
{
    public static void Postfix(Pawn pawn, Thing thing, ref int bandwidthLost, ref bool __result)
    {
        if (!ModsConfig.BiotechActive || pawn?.mechanitor == null || thing == null) return;
        var comp = thing.TryGetComp<CompMechaArmorUpgrade>();
        if (comp == null || comp.Tier <= 0) return;

        int extra = Mathf.RoundToInt(comp.GetEquippedOffsetBonus(StatDefOf.MechBandwidth));
        if (extra <= 0) return;

        int totalItemBandwidth = Mathf.RoundToInt(thing.def.equippedStatOffsets.GetStatOffsetFromList(StatDefOf.MechBandwidth)) + extra;
        int freeBandwidth = pawn.mechanitor.TotalBandwidth - pawn.mechanitor.UsedBandwidth;
        if (totalItemBandwidth > freeBandwidth)
        {
            bandwidthLost = totalItemBandwidth;
            __result = true;
        }
    }
}

[HarmonyPatch(typeof(Thing), nameof(Thing.GetFloatMenuOptions))]
internal static class Patch_MechaArmor_ChipFloatMenu
{
    public static void Postfix(Thing __instance, Pawn selPawn, ref IEnumerable<FloatMenuOption> __result)
    {
        if (!ModsConfig.BiotechActive || __instance == null || selPawn == null) return;
        var comp = CompMechaArmorUpgrade.GetWornUpgradeableArmor(selPawn);
        if (comp == null || comp.NextChipDef != __instance.def) return;

        var list = new List<FloatMenuOption>(__result);
        if (!selPawn.CanReach(__instance, PathEndMode.ClosestTouch, Danger.Deadly))
        {
            list.Add(new FloatMenuOption(
                "MCW.MechaArmor.FloatMenuInsert".Translate(__instance.LabelShortCap, comp.parent.LabelShortCap) + " (" + "NoPath".Translate() + ")",
                null));
        }
        else if (!selPawn.CanReserve(__instance))
        {
            list.Add(new FloatMenuOption(
                "MCW.MechaArmor.FloatMenuInsert".Translate(__instance.LabelShortCap, comp.parent.LabelShortCap) + " (" + "Reserved".Translate() + ")",
                null));
        }
        else
        {
            list.Add(new FloatMenuOption(
                "MCW.MechaArmor.FloatMenuInsert".Translate(__instance.LabelShortCap, comp.parent.LabelShortCap),
                () => comp.StartInsertChipJob(selPawn, __instance)));
        }
        __result = list;
    }
}
