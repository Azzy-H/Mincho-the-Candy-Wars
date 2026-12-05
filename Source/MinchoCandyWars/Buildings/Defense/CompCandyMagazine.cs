using RimWorld;
using Verse;

namespace MinchoCandyWars.Buildings.Defense;

public sealed class CompCandyMagazine : CompRefuelable
{
    private bool countedInRounds = true;

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Values.Look(ref countedInRounds, "mcwMagazineCountedInRounds", false);
        if (Scribe.mode != LoadSaveMode.PostLoadInit || countedInRounds) return;

        // Pre-update saves record three fuel units per triple-launcher shot and four per cannon shot.
        float oldUnitsPerShot = parent.def.defName == "MCW_Turret_TurbineLollipop" ? 3f : 4f;
        float rounds = Math.Min(Props.fuelCapacity, MathF.Floor(Fuel / oldUnitsPerShot));
        ConsumeFuel(Fuel - rounds);
        countedInRounds = true;
    }
}
