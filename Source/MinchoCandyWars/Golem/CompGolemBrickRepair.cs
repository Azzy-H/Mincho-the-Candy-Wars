using RimWorld;
using UnityEngine;
using Verse;

namespace MinchoCandyWars.Golem;

public sealed class CompProperties_GolemBrickRepair : CompProperties
{
    public int maxIngredientCount;
    public int defaultTargetCount;
    public int startingIngredientCount;

    public CompProperties_GolemBrickRepair() => compClass = typeof(CompGolemBrickRepair);
}

public sealed class CompGolemBrickRepair : ThingComp, IThingHolder
{
    private const int PartCost = 10;
    private const float HealingPerBrick = 35f;
    private ThingOwner<Thing> innerContainer;
    private int maxToFill;
    private bool targetInitialized;
    private bool autoRepairEnabled = true;
    private bool bricksDroppedOnDeath;
    private int nextSparkTick;
    private Gizmo_GolemBrickRepair? slider;

    public CompGolemBrickRepair() => innerContainer = new ThingOwner<Thing>(this, oneStackOnly: false);

    private CompProperties_GolemBrickRepair Props => (CompProperties_GolemBrickRepair)props;
    internal static ThingDef Brick => MCW_ThingDefOf.Mincho_BlocksMintchoco;
    public int Capacity => Props.maxIngredientCount;
    public int IngredientCount => innerContainer.TotalStackCountOfDef(Brick);
    public int AmountToAutofill => Math.Max(0, MaxToFill - IngredientCount);
    public int MaxToFill
    {
        get => maxToFill;
        set
        {
            maxToFill = Math.Clamp(value, 0, Capacity);
            targetInitialized = true;
        }
    }

    IThingHolder IThingHolder.ParentHolder => (Pawn)parent;
    public ThingOwner GetDirectlyHeldThings() => innerContainer;
    public void GetChildHolders(List<IThingHolder> outChildren) =>
        ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, innerContainer);

    private void InitializeStorage()
    {
        innerContainer ??= new ThingOwner<Thing>(this, oneStackOnly: false);
        MaxToFill = targetInitialized ? maxToFill : Props.defaultTargetCount;
    }

    public override void PostPostMake()
    {
        base.PostPostMake();
        InitializeStorage();
        int count = Math.Min(Props.startingIngredientCount, Capacity);
        while (count > 0)
        {
            var stack = ThingMaker.MakeThing(Brick);
            stack.stackCount = Math.Min(count, Brick.stackLimit);
            count -= stack.stackCount;
            innerContainer.TryAdd(stack);
        }
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Deep.Look(ref innerContainer, "mcwRepairBricks", this);
        Scribe_Values.Look(ref maxToFill, "mcwBrickMaxToFill");
        Scribe_Values.Look(ref targetInitialized, "mcwBrickTargetInitialized");
        Scribe_Values.Look(ref autoRepairEnabled, "mcwBrickAutoRepairEnabled", true);
        Scribe_Values.Look(ref bricksDroppedOnDeath, "mcwBricksDroppedOnDeath");
        if (Scribe.mode is LoadSaveMode.LoadingVars or LoadSaveMode.PostLoadInit)
            InitializeStorage();
    }

    internal int LoadBricks(Thing carried)
    {
        if (carried.def != Brick) return 0;
        int before = IngredientCount;
        int count = Math.Min(carried.stackCount, MaxToFill - before);
        if (count <= 0) return 0;
        // 1.7 合并整堆后转移接口可能返回 0，以入仓前后的实际差额为准。
        innerContainer.TryAddOrTransfer(carried, count);
        int moved = IngredientCount - before;
        if (moved > 0) bricksDroppedOnDeath = false; // 复活后重新装填
        return moved;
    }

    private void Consume(int count)
    {
        for (int i = innerContainer.Count - 1; i >= 0 && count > 0; i--)
        {
            Thing stack = innerContainer[i];
            if (stack.def != Brick) continue;
            int take = Math.Min(stack.stackCount, count);
            innerContainer.Take(stack, take).Destroy();
            count -= take;
        }
    }

    // 与 MechRepairUtility 一样，先修轻伤。Heal 会通知健康系统，不能持有遍历中的枚举器。
    private static Hediff_Injury? NextInjury(HediffSet set)
    {
        Hediff_Injury? result = null;
        foreach (Hediff h in set.hediffs)
            if (h is Hediff_Injury injury && injury.Severity > 0 &&
                (result == null || injury.Severity < result.Severity)) result = injury;
        return result;
    }

    private static bool RepairInjuries(HediffSet set)
    {
        float left = HealingPerBrick;
        while (left > 0 && NextInjury(set) is { } injury)
        {
            float amount = Math.Min(left, injury.Severity);
            injury.Heal(amount);
            left -= amount;
        }
        return left < HealingPerBrick;
    }

    private static int RepairInterval(bool drafted, bool missingPart) =>
        (drafted ? 60 : 30) * (missingPart ? 3 : 1);

    public override void CompTick()
    {
        if (!autoRepairEnabled || parent is not Pawn { Spawned: true, Dead: false } pawn ||
            !GenTicks.IsTickInterval(pawn.thingIDNumber, RepairInterval(pawn.Drafted, false)) ||
            pawn.Faction != Faction.OfPlayer || IngredientCount == 0 || !MechRepairUtility.CanRepair(pawn)) return;

        var set = pawn.health.hediffSet;
        if (RepairInjuries(set))
        {
            Consume(1);
        }
        else
        {
            if (IngredientCount < PartCost ||
                !GenTicks.IsTickInterval(pawn.thingIDNumber, RepairInterval(pawn.Drafted, true))) return;
            var roots = set.GetMissingPartsCommonAncestors();
            // 保持 RepairTick 的 hediff 顺序，跳过父部位缺失或已被假体替代的部位。
            var part = set.hediffs.FirstOrDefault(h => h is Hediff_MissingPart missing &&
                missing.Part?.parent != null && roots.Contains(missing));
            if (part == null) return;
            pawn.health.RemoveHediff(part);
            Consume(PartCost);
        }
        if (pawn.Map == Find.CurrentMap && GenTicks.TicksGame >= nextSparkTick)
        {
            FleckMaker.ThrowMicroSparks(pawn.DrawPos, pawn.Map);
            nextSparkTick = GenTicks.TicksGame + 60;
        }
    }

    private void DropOnDeath(Map? map)
    {
        if (bricksDroppedOnDeath || map == null || !parent.PositionHeld.InBounds(map)) return;
        bricksDroppedOnDeath = innerContainer.TryDropAll(parent.PositionHeld, map, ThingPlaceMode.Near);
    }

    public override void Notify_Killed(Map prevMap, DamageInfo? dinfo = null)
    {
        base.Notify_Killed(prevMap, dinfo);
        DropOnDeath(prevMap);
    }

    public override void PostDestroy(DestroyMode mode, Map previousMap)
    {
        base.PostDestroy(mode, previousMap);
        DropOnDeath(previousMap);
    }

    private void Unload()
    {
        if (!parent.Spawned) return;
        MaxToFill = 0;
        slider = null; // Gizmo_Slider 缓存了拖动目标，需要同步清零。
        innerContainer.TryDropAll(parent.Position, parent.Map, ThingPlaceMode.Near);
    }

    public override string CompInspectStringExtra() =>
        "MCW.Bricks.Inspect".Translate(IngredientCount, Capacity,
            (autoRepairEnabled ? "MCW.Bricks.On" : "MCW.Bricks.Off").Translate());

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        if (parent is not Pawn { Dead: false } pawn || pawn.Faction != Faction.OfPlayer) yield break;
        if (Find.Selector.SingleSelectedThing == pawn)
            yield return slider ??= new Gizmo_GolemBrickRepair(this);
        yield return new Command_Toggle
        {
            icon = Brick.uiIcon,
            defaultLabel = "MCW.Bricks.Toggle".Translate(),
            defaultDesc = "MCW.Bricks.ToggleDesc".Translate(),
            isActive = () => autoRepairEnabled,
            toggleAction = () => autoRepairEnabled = !autoRepairEnabled
        };
        if (IngredientCount > 0 && pawn.Spawned)
            yield return new Command_Action
            {
                icon = TexButton.Drop,
                defaultLabel = "MCW.Bricks.Unload".Translate(),
                defaultDesc = "MCW.Bricks.UnloadDesc".Translate(),
                action = Unload
            };
    }
}

public sealed class Gizmo_GolemBrickRepair(CompGolemBrickRepair comp) : Gizmo_Slider
{
    protected override float Width => 220f;
    protected override string Title => "MCW.Bricks.Title".Translate();
    protected override bool IsDraggable => true;
    protected override bool DraggingBar { get; set; }
    protected override int Increments => comp.Capacity;
    protected override float ValuePercent => (float)comp.IngredientCount / comp.Capacity;
    protected override string BarLabel => $"{comp.IngredientCount} / {comp.Capacity}";
    protected override float Target
    {
        get => (float)comp.MaxToFill / comp.Capacity;
        set => comp.MaxToFill = Mathf.RoundToInt(value * comp.Capacity);
    }
    protected override string GetTooltip() => "MCW.Bricks.Tip".Translate(comp.MaxToFill);
}
