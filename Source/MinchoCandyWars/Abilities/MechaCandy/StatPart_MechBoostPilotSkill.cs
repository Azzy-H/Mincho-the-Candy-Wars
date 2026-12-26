using RimWorld;
using Verse;

namespace MinchoCandyWars.Abilities.MechaCandy;

public sealed class StatPart_MechBoostPilotSkill : StatPart
{
    private SkillDef Skill => parentStat == StatDefOf.ShootingAccuracyPawn ||
                              parentStat == StatDefOf.RangedCooldownFactor ||
                              parentStat == StatDefOf.AimingDelayFactor
        ? SkillDefOf.Shooting : SkillDefOf.Melee;

    private static int? Level(Pawn pilot, SkillDef skill)
    {
        var record = pilot.skills.GetSkill(skill);
        return record.TotallyDisabled ? null : Math.Max(0, record.Level);
    }

    private static Pawn? PilotFor(StatRequest req)
    {
        if (req.Thing is Pawn host &&
            host.health?.hediffSet?.GetFirstHediffOfDef(MCW_HediffDefOf.MCW_MechBoost)
                is Hediff_MechBoost { Pilot: { Dead: false, skills: not null } pilot })
            return pilot;
        return null;
    }

    internal static int ActiveLevel(StatRequest req, SkillDef skill) =>
        PilotFor(req) is { } pilot ? Level(pilot, skill) ?? 0 : 0;

    // Hediff factors have already been applied. The three point bonuses enter the native curves next.
    private static float Damage(int level) => 1f + 0.15f * level;
    private static float Cooldown(int level) => 1f / (1f + 0.15f * level);
    private static float Aim(int level) => 1f / (1f + 0.15f * level);

    private static int Points(int level) => level * 3;

    private float? Factor(int level)
    {
        if (parentStat == StatDefOf.MeleeDamageFactor) return Damage(level);
        if (parentStat == StatDefOf.MeleeCooldownFactor || parentStat == StatDefOf.RangedCooldownFactor)
            return Cooldown(level);
        if (parentStat == StatDefOf.AimingDelayFactor) return Aim(level);
        return null;
    }

    public override void TransformValue(StatRequest req, ref float val)
    {
        int level = ActiveLevel(req, Skill);
        if (level > 0)
            val = Factor(level) is float factor ? val * factor : val + Points(level);
    }

    public override bool ForceShow(StatRequest req) => ActiveLevel(req, Skill) > 0;

    private static string Multiplier(float factor) => $"×{factor * 100f:G4}%";

    public override string ExplanationPart(StatRequest req)
    {
        if (PilotFor(req) is not { } pilot || Level(pilot, Skill) is not int level || level <= 0)
            return string.Empty;

        string bonus = Factor(level) is float factor ? Multiplier(factor) : $"+{Points(level)}";
        return "MinchoCandyWars.MechBoostSkill".Translate(pilot.LabelShort, Skill.LabelCap, level, bonus);
    }

    internal static string PilotTip(Pawn pilot)
    {
        string header = "MinchoCandyWars.MechBoostPilot".Translate(pilot.Name?.ToStringFull ?? pilot.LabelShort);
        return header + "\n" + SkillTip(pilot, SkillDefOf.Melee) + "\n" + SkillTip(pilot, SkillDefOf.Shooting);
    }

    private static string SkillTip(Pawn pilot, SkillDef skill)
    {
        if (Level(pilot, skill) is not int level)
            return "MinchoCandyWars.MechBoostDisabled".Translate(skill.LabelCap);
        if (level == 0)
            return "MinchoCandyWars.MechBoostZero".Translate(skill.LabelCap);

        return skill == SkillDefOf.Melee
            ? "MinchoCandyWars.MechBoostMelee".Translate(level, Multiplier(Damage(level)), Multiplier(Cooldown(level)), Points(level))
            : "MinchoCandyWars.MechBoostShooting".Translate(level, Multiplier(Cooldown(level)), Multiplier(Aim(level)), Points(level));
    }
}

// Vanilla checks showIfUndefined before StatPart.ForceShow for MeleeCooldownFactor.
public sealed class StatWorker_MechBoostMeleeCooldown : StatWorker
{
    public override bool ShouldShowFor(StatRequest req) =>
        base.ShouldShowFor(req) || (!stat.alwaysHide && StatPart_MechBoostPilotSkill.ActiveLevel(req, SkillDefOf.Melee) > 0);
}
