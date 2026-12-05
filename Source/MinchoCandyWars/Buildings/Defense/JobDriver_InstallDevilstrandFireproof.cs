using Verse;
using Verse.AI;

namespace MinchoCandyWars.Buildings.Defense;

public class JobDriver_InstallDevilstrandFireproof : JobDriver
{
    private CompDevilstrandFireproof? Comp => job.targetA.Thing?.TryGetComp<CompDevilstrandFireproof>();

    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed) &&
        (!job.targetB.IsValid || pawn.Reserve(job.targetB, job, 1, job.count, null, errorOnFailed));

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        this.FailOn(() => Comp?.CanWork != true);
        // Keep the toil indices stable across saves, including after delivered stacks vanish.
        var gotoBuilding = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        yield return Toils_Jump.JumpIf(gotoBuilding, () => !job.targetB.IsValid || Comp?.ClothNeeded == 0);
        yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.ClosestTouch)
            .FailOnDestroyedNullOrForbidden(TargetIndex.B);
        yield return Toils_Haul.StartCarryThing(TargetIndex.B)
            .FailOnDestroyedNullOrForbidden(TargetIndex.B);
        yield return gotoBuilding;
        var deliver = ToilMaker.MakeToil("DeliverDevilstrand");
        deliver.initAction = () =>
        {
            Thing carried = pawn.carryTracker.CarriedThing;
            if (carried != null) Comp?.Deliver(carried);
        };
        deliver.defaultCompleteMode = ToilCompleteMode.Instant;
        yield return deliver;

        var work = ToilMaker.MakeToil("InstallDevilstrandFireproof");
        work.initAction = () => { if (Comp?.ClothNeeded != 0) ReadyForNextToil(); };
        work.tickAction = () =>
        {
            var comp = Comp;
            if (comp == null || !comp.CanWork) { EndJobWith(JobCondition.Incompletable); return; }
            pawn.rotationTracker.FaceTarget(job.targetA);
            comp.WorkTick();
            if (comp.Upgraded) ReadyForNextToil();
        };
        work.defaultCompleteMode = ToilCompleteMode.Never;
        work.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        work.WithProgressBar(TargetIndex.A, () => Comp?.Progress ?? 0f);
        yield return work;
    }
}
