using System.Collections.Generic;
using RimWorld;
using Verse;
using Mincho_The_Mint_Choco_Slime;
using HarmonyLib;

namespace MinchoCandyWars.Abilities.MechaCandy;

// Use the native ability charge lifecycle instead of the greatsword verb's unconditional cooldown.
public class BoostGolemAbility : Ability
{
    public BoostGolemAbility(Pawn pawn) : base(pawn) { }
    public BoostGolemAbility(Pawn pawn, AbilityDef def) : base(pawn, def) { }
    public void NotifyJumpSucceeded() => PreActivate(null);
}

public class Verb_BoostGolemJump : Verb_JumpAttack
{
    protected override bool TryCastShot()
    {
        if (Ability is not BoostGolemAbility ability || !ability.CanCast ||
            !CasterPawn.health.hediffSet.HasHediff(MCW_HediffDefOf.MCW_MechBoost))
            return false;
        BoostGolemLanding.MarkBoostJump(CasterPawn);
        if (!DoJump(CasterPawn, currentTarget, null, verbProps, ability, default,
                VerbProperties_JumpAttack.pawnFlyerOverrideDef))
        {
            BoostGolemLanding.ClearBoostJump(CasterPawn);
            return false;
        }
        ability.NotifyJumpSucceeded();
        return true;
    }
}

// The greatsword flyer reads damage from a held weapon. Mincho golems (standard & advanced) stun on landing ONLY for the Qianji boost leap,
// preserving MCW_GreatswordGolem's own native MCW_GreatswordGolem_JumpAttack lethal slash damage.
[HarmonyPatch(typeof(PawnJumpAttack), "AddDamage")]
static class BoostGolemLanding
{
    private static readonly Dictionary<int, int> ActiveBoostJumpTicks = new();

    internal static void MarkBoostJump(Pawn pawn)
    {
        if (pawn != null) ActiveBoostJumpTicks[pawn.thingIDNumber] = Find.TickManager?.TicksGame ?? 0;
    }

    internal static void ClearBoostJump(Pawn pawn)
    {
        if (pawn != null) ActiveBoostJumpTicks.Remove(pawn.thingIDNumber);
    }

    internal static bool IsMinchoGolem(ThingDef? def) => def != null && (
        def == MCW_ThingDefOf.MCW_Mech_Golem
        || def.defName == "MCW_Mech_ShieldGolem"
        || def.defName == "MCW_Mech_GreatswordGolem"
        || def.defName == "MCW_Mech_UltraIceCreamCannonGolem");

    static bool Prefix(PawnJumpAttack __instance, Pawn pawn, int radius)
    {
        if (pawn == null || !IsMinchoGolem(pawn.def) ||
            !pawn.health.hediffSet.HasHediff(MCW_HediffDefOf.MCW_MechBoost)) return true;

        int now = Find.TickManager?.TicksGame ?? 0;
        if (!ActiveBoostJumpTicks.TryGetValue(pawn.thingIDNumber, out int startTick) || now - startTick > 240)
            return true;
        ActiveBoostJumpTicks.Remove(pawn.thingIDNumber);

        float power = pawn.def.tools is { Count: > 0 }
            ? pawn.def.tools.Max(t => t.power)
            : (pawn.equipment?.Primary?.def?.tools is { Count: > 0 } eqTools ? eqTools.Max(t => t.power) : 60f);
        IntVec3 center = __instance.DestinationPos.ToIntVec3();
        foreach (var target in GenRadial.RadialDistinctThingsAround(center, __instance.Map, radius, true).ToList())
            if (target is Pawn enemy && enemy.HostileTo(pawn) && GenSight.LineOfSight(center, target.Position, __instance.Map))
                target.TakeDamage(new DamageInfo(DamageDefOf.Stun, power, instigator:pawn));
        return false;
    }
}
