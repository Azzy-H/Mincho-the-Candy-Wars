using RimWorld;
using Verse;
using Verse.AI;

namespace MinchoCandyWars.Golem;

public sealed class WorkGiver_HaulToGolemRepair : WorkGiver_Scanner
{
    // 1.7 的 FloatMenuOptionProvider_WorkGivers 也会用 forced=true 扫描点中的己方 Pawn。
    public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForGroup(ThingRequestGroup.Pawn);

    public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn) =>
        pawn.Map.mapPawns.SpawnedPawnsInFaction(pawn.Faction);

    private Thing? FindBricks(Pawn worker, Thing t, bool forced, out int count)
    {
        count = 0;
        if (t is not Pawn { Spawned: true, Dead: false } golem || worker == golem ||
            worker.Faction != Faction.OfPlayer || golem.Faction != worker.Faction ||
            golem.Map != worker.Map || golem.GetComp<CompGolemBrickRepair>() is not { } comp ||
            comp.AmountToAutofill <= 0 || t.IsForbidden(worker) ||
            !worker.CanReserveAndReach(t, PathEndMode.Touch, MaxPathDanger(worker), ignoreOtherReservations: forced))
            return null;

        var def = CompGolemBrickRepair.Brick;
        int limit = Math.Min(worker.carryTracker.MaxStackSpaceEver(def), comp.AmountToAutofill);
        if (limit <= 0) return null;
        var stack = GenClosest.ClosestThingReachable(worker.Position, worker.Map, ThingRequest.ForDef(def),
            PathEndMode.ClosestTouch, TraverseParms.For(worker, MaxPathDanger(worker)),
            validator: item => !item.IsForbidden(worker) && worker.CanReserve(item));
        if (stack == null)
        {
            if (forced) JobFailReason.Is("MCW.Bricks.NoBricks".Translate());
            return null;
        }
        count = Math.Min(stack.stackCount, limit);
        return stack;
    }

    public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false) =>
        FindBricks(pawn, t, forced, out _) != null;

    public override Job? JobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        var stack = FindBricks(pawn, t, forced, out int count);
        if (stack == null) return null;
        var job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("MCW_HaulBricksToGolem"), stack, t);
        job.count = count;
        return job;
    }
}

public sealed class JobDriver_HaulBricksToGolem : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetB, job, errorOnFailed: errorOnFailed) &&
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    private CompGolemBrickRepair? Destination =>
        TargetThingB is Pawn { Dead: false, Spawned: true } golem &&
        golem.Map == pawn.Map && golem.Faction == Faction.OfPlayer && pawn.Faction == golem.Faction
            ? golem.GetComp<CompGolemBrickRepair>() : null;

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedNullOrForbidden(TargetIndex.B);
        this.FailOn(() => Destination is not { AmountToAutofill: > 0 });
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch)
            .FailOnDespawnedNullOrForbidden(TargetIndex.A)
            .FailOnSomeonePhysicallyInteracting(TargetIndex.A);
        yield return Toils_Haul.StartCarryThing(TargetIndex.A);
        // 始终追踪魔像本身。装填前再核对距离和缺口，剩余砖由原版结束任务时放下。
        yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);
        yield return Toils_General.Do(() =>
        {
            if (Destination is not { } comp || !pawn.CanReachImmediate(job.targetB, PathEndMode.Touch) ||
                pawn.carryTracker.CarriedThing is not { } stack || comp.LoadBricks(stack) == 0)
                EndJobWith(JobCondition.Incompletable);
        });
    }
}
