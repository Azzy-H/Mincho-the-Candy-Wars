using RimWorld;
using Verse;
using MinchoCandyWars.Abilities;

namespace MinchoCandyWars.Abilities.NectarCandy
{
    public class HediffCompProperties_MannaFairyShield : HediffCompProperties
    {
        public int hitpoints = 200;
        public int hitpointsOnReset = 40;
        public int startingTicksToReset = 7200;

        public HediffCompProperties_MannaFairyShield()
        {
            compClass = typeof(HediffComp_MannaFairyShield);
        }
    }

    /// <summary>
    /// 甘露妖精护盾 —— 护盾腰带式个人护盾，仅吸收伤害，不干扰投射物。
    /// </summary>
    /// 
    public class HediffComp_MannaFairyShield : HediffComp_EnergyShield
    {
        private bool stateSaved;

        public HediffCompProperties_MannaFairyShield Props => (HediffCompProperties_MannaFairyShield)props;

        public override float EnergyMax
        {
            get
            {
                CompMinchoCore? core = Pawn?.GetComp<CompMinchoCore>();
                if (core != null)
                    return (float)core.CurrentMaxCandyValue;
                return Props.hitpoints;
            }
        }

        public override string CompDescriptionExtra =>
            "MinchoCandyWars.UI.HealthTips.MannaShield".Translate(
                Energy.ToString("0.#"), EnergyMax.ToString("0.#"), StartingTicksToReset.ToStringTicksToPeriod());

        protected override float EnergyGainPerTick => EnergyMax / Props.startingTicksToReset;
        public override int StartingTicksToReset => Props.startingTicksToReset;
        protected override float EnergyOnReset => Props.hitpointsOnReset > 0 ? Props.hitpointsOnReset : EnergyMax * 0.2f;

        private CompMinchoCore? FindOwnerCore()
        {
            if (parent is Hediff_MannaFairyBuff buff && buff.sourcePawn != null)
            {
                return buff.sourcePawn.GetComp<CompMinchoCore>();
            }
            if (Pawn != null)
            {
                // 优先核对明确派遣关系，避免旧档中受援者恰好有自身妖精时误抢派遣者护盾。
                if (Pawn.MapHeld != null)
                {
                    foreach (Pawn candidate in Pawn.MapHeld.mapPawns.AllPawns)
                    {
                        if (candidate == Pawn) continue;
                        var fairy = candidate.health?.hediffSet?.GetFirstHediffOfDef(MCW_HediffDefOf.MCW_MannaFairy) as Hediff_MannaFairy;
                        if (fairy?.dispatchedTo == Pawn)
                        {
                            return candidate.GetComp<CompMinchoCore>();
                        }
                    }
                }
                var ownFairy = Pawn.health?.hediffSet?.GetFirstHediffOfDef(MCW_HediffDefOf.MCW_MannaFairy) as Hediff_MannaFairy;
                if (ownFairy != null && ownFairy.dispatchedTo == null)
                {
                    return Pawn.GetComp<CompMinchoCore>();
                }
            }
            return null;
        }

        public override void CompPostPostRemoved()
        {
            if (!stateSaved)
            {
                stateSaved = true;
                FindOwnerCore()?.SaveMannaFairyShieldState(energy, ticksToReset);
            }
            base.CompPostPostRemoved();
        }
    }
}