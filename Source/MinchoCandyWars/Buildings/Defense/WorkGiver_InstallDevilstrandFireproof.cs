using RimWorld;
using Verse;
using Verse.AI;

namespace MinchoCandyWars.Buildings.Defense;

public class WorkGiver_InstallDevilstrandFireproof : WorkGiver_Scanner
{
    public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForGroup(ThingRequestGroup.BuildingArtificial);
    public override PathEndMode PathEndMode => PathEndMode.Touch;

    internal static Thing? FindCloth(Pawn pawn, Thing building) =>
        GenClosest.ClosestThingReachable(pawn.Position, pawn.Map, ThingRequest.ForDef(CompDevilstrandFireproof.ClothDef),
            PathEndMode.ClosestTouch, TraverseParms.For(pawn), 9999f,
            t => !t.IsForbidden(pawn) && pawn.CanReserve(t) &&
                 pawn.CanReach(building, PathEndMode.Touch, Danger.Some));

    public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        var comp = t.TryGetComp<CompDevilstrandFireproof>();
        return comp?.CanWork == true && !t.IsForbidden(pawn) &&
               pawn.CanReserveAndReach(t, PathEndMode.Touch, Danger.Some) &&
               (comp.ClothNeeded == 0 || FindCloth(pawn, t) != null);
    }

    public override Job? JobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        if (!HasJobOnThing(pawn, t, forced)) return null;
        var comp = t.TryGetComp<CompDevilstrandFireproof>();
        var job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("MCW_InstallDevilstrandFireproof"), t);
        if (comp.ClothNeeded > 0)
        {
            Thing? cloth = FindCloth(pawn, t);
            if (cloth == null) return null;
            job.targetB = cloth;
            job.count = Math.Min(Math.Min(comp.ClothNeeded, cloth.stackCount), pawn.carryTracker.MaxStackSpaceEver(cloth.def));
        }
        return job;
    }
}
