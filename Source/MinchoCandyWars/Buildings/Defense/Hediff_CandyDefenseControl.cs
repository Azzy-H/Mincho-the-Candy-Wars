using MinchoCandyWars.Anomaly;
using Verse;

namespace MinchoCandyWars.Buildings.Defense;

public class Hediff_CandyDefenseControl : HediffWithComps
{
    private int expiresAt = -1;
    private int legacyIceCreamExpiresAt = -1;
    public override bool ShouldRemove => base.ShouldRemove || Find.TickManager.TicksGame >= Math.Max(expiresAt, legacyIceCreamExpiresAt);

    internal static void ApplyMineCoating(Pawn pawn)
    {
        if (!pawn.Dead && pawn.RaceProps.IsFlesh && !pawn.RaceProps.IsMechanoid)
            ApplyUntil(pawn, "MCW_CandyDefenseControl", Find.TickManager.TicksGame + 240);
    }

    internal static void ApplyIceCream(Pawn pawn, int ticks)
    {
        if (!pawn.Dead && !MintAddiction.IsMincho(pawn))
            ApplyUntil(pawn, "MCW_IceCreamSlow", Find.TickManager.TicksGame + ticks);
    }

    private static void ApplyUntil(Pawn pawn, string defName, int until)
    {
        var def = DefDatabase<HediffDef>.GetNamed(defName);
        if (pawn.health.hediffSet.GetFirstHediffOfDef(def) is Hediff_CandyDefenseControl existing)
        {
            existing.expiresAt = Math.Max(existing.expiresAt, until);
            return;
        }
        var hediff = (Hediff_CandyDefenseControl)HediffMaker.MakeHediff(def, pawn);
        hediff.expiresAt = until;
        pawn.health.AddHediff(hediff);
    }

    public override void PostTickInterval(int delta)
    {
        base.PostTickInterval(delta);
        if (legacyIceCreamExpiresAt < 0) return;
        int remaining = legacyIceCreamExpiresAt - Find.TickManager.TicksGame;
        legacyIceCreamExpiresAt = -1;
        if (remaining > 0) ApplyIceCream(pawn, remaining);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref expiresAt, "expiresAt", -1);
        // The old shared effect stored independent end times. Preserve both sources across a save upgrade.
        Scribe_Values.Look(ref legacyIceCreamExpiresAt, "iceCreamExpiresAt", -1);
    }
}
