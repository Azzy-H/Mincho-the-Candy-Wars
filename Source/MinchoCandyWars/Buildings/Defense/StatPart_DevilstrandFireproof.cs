using RimWorld;
using Verse;

namespace MinchoCandyWars.Buildings.Defense;

public class StatPart_DevilstrandFireproof : StatPart
{
    public override void TransformValue(StatRequest req, ref float val)
    {
        if (req.HasThing && req.Thing.TryGetComp<CompDevilstrandFireproof>()?.Upgraded == true) val = 0f;
    }

    public override string? ExplanationPart(StatRequest req) =>
        req.HasThing && req.Thing.TryGetComp<CompDevilstrandFireproof>()?.Upgraded == true
            ? "MCW_FireproofStat".Translate().ToString() : null;
}

[StaticConstructorOnStartup]
internal static class CandyDefenseStats
{
    static CandyDefenseStats()
    {
        // Add a part to the vanilla stat without replacing it or requiring a patch file.
        var stat = StatDefOf.Flammability;
        stat.parts ??= new List<StatPart>();
        if (stat.parts.Any(p => p is StatPart_DevilstrandFireproof)) return;
        stat.parts.Add(new StatPart_DevilstrandFireproof { parentStat = stat });
        stat.Worker.TryClearCache();
    }
}
