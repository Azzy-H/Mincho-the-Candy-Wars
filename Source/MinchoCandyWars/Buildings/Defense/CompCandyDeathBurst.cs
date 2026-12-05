using RimWorld;
using Verse;
using Verse.Sound;

namespace MinchoCandyWars.Buildings.Defense;

public class CompProperties_CandyDeathBurst : CompProperties
{
    public CompProperties_CandyDeathBurst() => compClass = typeof(CompCandyDeathBurst);
}

public class CompCandyDeathBurst : ThingComp
{
    private bool combatDamage;

    public override void PostPreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
    {
        absorbed = false;
        // Lethal damage destroys the parent before PostPostApplyDamage is called.
        combatDamage = dinfo.Amount > 0 && dinfo.Def.ExternalViolenceFor(parent);
    }

    public override void PostDestroy(DestroyMode mode, Map previousMap)
    {
        if (mode != DestroyMode.KillFinalize || !combatDamage || previousMap == null) return;
        FoamAt(parent.Position, previousMap);
    }

    internal static void FoamAt(IntVec3 cell, Map map)
    {
        // Visuals and sound only: no explosion, damage, filth or extinguishing gameplay.
        var target = new TargetInfo(cell, map);
        var effect = DefDatabase<EffecterDef>.GetNamed("ExtinguisherPuffSmall").Spawn();
        effect.Trigger(target, target);
        effect.Cleanup();
        DefDatabase<SoundDef>.GetNamed("Foam_Impact").PlayOneShot(target);
    }
}
