using RimWorld;
using Verse;

namespace MinchoCandyWars.Buildings.Defense;

public class Building_TrapPoppingCandy : Building_Trap
{
    private int detonateAt = -1;
    private bool detonated;
    public override bool ShouldShowTrapDamageStat => false;

    protected override void SpringSub(Pawn p) => StartFuse();

    private void StartFuse()
    {
        if (detonateAt >= 0 || detonated) return;
        detonateAt = Find.TickManager.TicksGame + 15;
    }

    public override void PostApplyDamage(DamageInfo dinfo, float totalDamageDealt)
    {
        base.PostApplyDamage(dinfo, totalDamageDealt);
        if (totalDamageDealt > 0 && Spawned) StartFuse();
    }

    protected override void Tick()
    {
        base.Tick();
        if (Spawned && detonateAt >= 0 && Find.TickManager.TicksGame >= detonateAt)
        {
            Detonate();
            // Building_Trap.Kill supplies vanilla auto-rebuild behavior.
            if (!Destroyed) Kill();
        }
    }

    public override void Kill(DamageInfo? dinfo = null, Hediff? exactCulprit = null)
    {
        if (Destroyed) return;
        if (Spawned && dinfo.HasValue && dinfo.Value.Def.ExternalViolenceFor(this)) Detonate();
        if (!Destroyed) base.Kill(dinfo, exactCulprit);
    }

    private void Detonate()
    {
        if (detonated || !Spawned) return;
        detonated = true; // Set before damage callbacks: adjacent mines may chain.
        Map map = Map;
        IntVec3 center = Position;
        PoppingCandyAftermath.Start(center, map);
        MintCreamResidue.Scatter(center, map, PoppingCandyAftermath.Radius, 5, 8);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref detonateAt, "detonateAt", -1);
        Scribe_Values.Look(ref detonated, "detonated", false);
    }
}
