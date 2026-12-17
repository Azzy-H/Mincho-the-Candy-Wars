using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MinchoCandyWars.Abilities.NectarCandy
{
    /// <summary>
    /// 甘露妖精 —— CandyTypeDef body5 的被动 hediff。
    /// LevelMet 仅用于决定 Buff 是否生成；Buff 生成后不做检测，由 Buff 自己查询 IsValid。
    /// 未派遣：自身享受 Buff (再生 + 闪避 + 护盾)
    /// 已派遣：目标爱人享受 Buff，自身失去
    /// </summary>
    [StaticConstructorOnStartup]
    public class Hediff_MannaFairy : HediffWithComps
    {
        public Pawn? dispatchedTo;

        private Hediff? buffHediff;

        private const int RequiredCore = 3;
        private const int RequiredBody = 5;

        private static readonly Texture2D RecallCommand = ContentFinder<Texture2D>.Get("UI/Gizmos/Abilities/Nectar/MCW_MannaFairyRecall");

        private CompMinchoCore? _cachedCore;

        private CompMinchoCore Core
        {
            get
            {
                if (_cachedCore == null)
                    _cachedCore = pawn.GetComp<CompMinchoCore>();
                return _cachedCore;
            }
        }

        public bool LevelMet
        {
            get
            {
                if (Core == null) return false;
                return Core.CurrentCandyType == MCW_DefOf.NectarCandy && Core.MinchoCoreGrade >= RequiredCore && Core.MinchoBodyGrade >= RequiredBody;
            }
        }

        /// <summary>
        /// Buff 查询此属性决定是否 ShouldRemove。
        /// 已派遣时始终有效（无条件通过）；未派遣时需等级达标。
        /// </summary>1
        internal bool IsValid
        {
            get
            {
                if (pawn.Dead) return false;
                if (dispatchedTo != null) return LevelMet && !dispatchedTo.Dead && !dispatchedTo.Destroyed;
                return LevelMet;
            }
        }

        public override bool ShouldRemove
        {
            get
            {
                if (pawn.Dead) return true;
                if (!IsValid) return true;
                return false;
            }
        }

        public override void PostAdd(DamageInfo? dinfo)
        {
            base.PostAdd(dinfo);
            if (LevelMet)
                ApplySelfBuff();
        }

        public override void PostTickInterval(int delta)
        {
            base.PostTickInterval(delta);



            if (!pawn.IsHashIntervalTick(60, delta))
                return;

            if (dispatchedTo != null)
            {
                if (dispatchedTo.Dead || dispatchedTo.Destroyed || dispatchedTo.Map != pawn.Map ||
                    (pawn.health.hediffSet.GetFirstHediffOfDef(MCW_HediffDefOf.MCW_MannaConnection) as Hediff_MannaConnection)?.pairedPawn != dispatchedTo)
                {
                    Recall();
                }
            }
            else if (LevelMet)
            {
                Hediff? existingBuff = pawn.health?.hediffSet?.GetFirstHediffOfDef(MCW_HediffDefOf.MCW_MannaFairyBuff);
                if (existingBuff == null)
                {
                    ApplySelfBuff();
                }
                else if (existingBuff is Hediff_MannaFairyBuff fb
                    && fb.sourcePawn != pawn
                    && !Hediff_MannaFairyBuff.HasIncomingProtection(pawn))
                {
                    if (fb.sourcePawn != null)
                    {
                        // 外部派遣来源已失效：先按原归属移除旧 Buff 以保存派遣者残盾，再重挂自身 Buff。
                        pawn.health!.RemoveHediff(fb);
                        ApplySelfBuff();
                    }
                    else if (!HasAnyDispatcher(pawn))
                    {
                        fb.sourcePawn = pawn;
                        buffHediff = fb;
                    }
                }
            }
        }

        public void EnsureSelfBuff()
        {
            if (dispatchedTo == null && IsValid)
            {
                ApplySelfBuff();
            }
        }

        public void DispatchTo(Pawn target)
        {
            if (!LevelMet) return;
            RemoveSelfBuff();
            dispatchedTo = target;
            ApplyTargetBuff();
        }

        public void Recall()
        {
            Pawn? prevTarget = dispatchedTo;
            dispatchedTo = null;
            RemoveTargetBuff(prevTarget);
            ApplySelfBuff();
        }

        private void ApplySelfBuff()
        {
            Pawn host = pawn;
            if (host == null || host.Dead || !LevelMet) return;

            if (host.health.hediffSet.GetFirstHediffOfDef(MCW_HediffDefOf.MCW_MannaFairyBuff) == null)
            {
                buffHediff = host.health.AddHediff(MCW_HediffDefOf.MCW_MannaFairyBuff);
                InitFairyBuff(buffHediff);
            }
        }

        private void RemoveSelfBuff()
        {
            Pawn host = pawn;
            if (host == null) return;

            if (buffHediff != null)
            {
                if (host.health.hediffSet.hediffs.Contains(buffHediff))
                {
                    if (buffHediff is Hediff_MannaFairyBuff ownFb)
                    {
                        if (ownFb.sourcePawn == null) ownFb.sourcePawn = pawn;
                        if (ownFb.sourcePawn == pawn) host.health.RemoveHediff(buffHediff);
                    }
                    else
                    {
                        host.health.RemoveHediff(buffHediff);
                    }
                }
                buffHediff = null;
            }
            else
            {
                Hediff? existing = host.health.hediffSet.GetFirstHediffOfDef(MCW_HediffDefOf.MCW_MannaFairyBuff);
                if (existing != null && !Hediff_MannaFairyBuff.HasIncomingProtection(host))
                {
                    if (existing is Hediff_MannaFairyBuff existingFb)
                    {
                        if (existingFb.sourcePawn == null) existingFb.sourcePawn = pawn;
                        if (existingFb.sourcePawn == pawn) host.health.RemoveHediff(existing);
                    }
                    else
                    {
                        host.health.RemoveHediff(existing);
                    }
                }
            }
        }

        private void ApplyTargetBuff()
        {
            if (dispatchedTo == null || dispatchedTo.Dead) return;

            if (dispatchedTo.health.hediffSet.GetFirstHediffOfDef(MCW_HediffDefOf.MCW_MannaFairyBuff) == null)
            {
                Hediff buff = dispatchedTo.health.AddHediff(MCW_HediffDefOf.MCW_MannaFairyBuff);
                InitFairyBuff(buff);
            }
        }

        private void InitFairyBuff(Hediff? buff)
        {
            if (buff is Hediff_MannaFairyBuff fairyBuff)
            {
                fairyBuff.sourcePawn = pawn;
            }
            if (Core != null
                && buff is HediffWithComps withComps
                && withComps.GetComp<HediffComp_MannaFairyShield>() is { } shield
                && Core.TryConsumeMannaFairyShieldState(out float savedEnergy, out int savedTicksToReset))
            {
                shield.RestoreShieldState(savedEnergy, savedTicksToReset);
            }
        }

        private void RemoveTargetBuff(Pawn? target)
        {
            if (target == null) return;

            Hediff? existing = target.health?.hediffSet?.GetFirstHediffOfDef(MCW_HediffDefOf.MCW_MannaFairyBuff);
            bool removedOurs = false;
            if (existing is Hediff_MannaFairyBuff fairyBuff)
            {
                if (fairyBuff.sourcePawn == null)
                {
                    // 旧档缺 sourcePawn：当前已存在明确派遣关系，先补齐派遣来源再移除。
                    fairyBuff.sourcePawn = pawn;
                }
                if (fairyBuff.sourcePawn == pawn)
                {
                    target.health!.RemoveHediff(existing);
                    removedOurs = true;
                }
            }
            else if (existing != null)
            {
                target.health!.RemoveHediff(existing);
                removedOurs = true;
            }

            // 若目标本身也拥有有效的未派遣甘露妖精，撤回派遣护盾后立即恢复其自身 Buff 与残盾缓存。
            if (removedOurs && !target.Dead)
            {
                var targetOwnFairy = target.health?.hediffSet?.GetFirstHediffOfDef(MCW_HediffDefOf.MCW_MannaFairy) as Hediff_MannaFairy;
                targetOwnFairy?.EnsureSelfBuff();
            }
        }

        private static bool HasAnyDispatcher(Pawn target)
        {
            if (target.MapHeld != null)
            {
                foreach (Pawn candidate in target.MapHeld.mapPawns.AllPawns)
                {
                    if (candidate == target) continue;
                    var fairy = candidate.health?.hediffSet?.GetFirstHediffOfDef(MCW_HediffDefOf.MCW_MannaFairy) as Hediff_MannaFairy;
                    if (fairy?.dispatchedTo == target) return true;
                }
            }
            return false;
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            if (!IsValid) yield break;

            if (dispatchedTo != null)
            {
                yield return new Command_Action
                {
                    defaultLabel = "MannaFairyRecall".Translate(),
                    defaultDesc = "MannaFairyRecallDesc".Translate(dispatchedTo.LabelShort),
                    icon = RecallCommand,
                    action = Recall
                };
            }
        }

        public override void PostRemoved()
        {
            base.PostRemoved();
            Pawn? prevTarget = dispatchedTo;
            dispatchedTo = null;
            RemoveSelfBuff();
            RemoveTargetBuff(prevTarget);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref dispatchedTo, "dispatchedTo");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (dispatchedTo != null)
                {
                    if (dispatchedTo.health?.hediffSet?.GetFirstHediffOfDef(MCW_HediffDefOf.MCW_MannaFairyBuff) is Hediff_MannaFairyBuff targetBuff
                        && targetBuff.sourcePawn == null)
                    {
                        targetBuff.sourcePawn = pawn;
                    }
                }
                else if (pawn?.health?.hediffSet?.GetFirstHediffOfDef(MCW_HediffDefOf.MCW_MannaFairyBuff) is Hediff_MannaFairyBuff selfBuff
                    && selfBuff.sourcePawn == null
                    && !HasAnyDispatcher(pawn))
                {
                    selfBuff.sourcePawn = pawn;
                }
            }
        }
    }
}

