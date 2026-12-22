using MinchoCandyWars.Abilities;
using MinchoCandyWars.Data;
using RimWorld;
using System;
using System.Reflection;
using Verse;

namespace MinchoCandyWars
{
    //核心数据组件
    public class CompMinchoCore : ThingComp
    {
        public CompProperties_MinchoCore Props => (CompProperties_MinchoCore)props;
        public Pawn pawn => (Pawn)parent;

        private int minchoCoreGrade = 0;

        private int minchoBodyGrade = 0;

        private CandyTypeDef? currentCandyType = null;

        /// <summary>上一次已应用到渲染树的糖饰，用于判断是否需要 SetDirty。</summary>
        private CandyTypeDef? lastDecorationCandyType = null;

        private float minchoCandyValue = 0;

        public CandyTypeStage? BodyStage => MinchoBodyGrade > 0 ? CurrentCandyType?.bodyStages[MinchoBodyGrade - 1] : null;

        public CandyTypeStage? CoreStage => MinchoCoreGrade > 0 ? CurrentCandyType?.coreStages[MinchoCoreGrade - 1] : null;
        public int intellectualPassion = 1;
        private bool showAbilityGizmos = true;
        public bool ShowAbilityGizmos
        {
            get => showAbilityGizmos;
            set
            {
                showAbilityGizmos = value;
            }
        }

        /// <summary>切离糖饰时保存技能冷却截止 Tick（defName → TicksGame），防止切糖清空 CD。</summary>
        private Dictionary<string, int> savedAbilityCooldownUntilTick = new Dictionary<string, int>();

        // 逐次充能与普通 CD 共用原版的同一个计时器。未耗尽的整组充能可能没有 CD。
        private Dictionary<string, int> savedAbilityCharges = new();

        /// <summary>切离琥珀糖 / 甘露妖精时保存护盾状态，防止来回切糖或派遣召回白嫖满盾。</summary>
        private bool hasSavedAmberonShield;
        private float savedAmberonShieldEnergy;
        private int savedAmberonShieldTicksToReset = -1;
        private bool hasSavedMannaFairyShield;
        private float savedMannaFairyShieldEnergy;
        private int savedMannaFairyShieldTicksToReset = -1;

        public override void Initialize(CompProperties props)
        {
            base.Initialize(props);
            if (Rand.Chance(0.25f)) intellectualPassion = 2;
        }
        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            RefreshMinchoAbilities();
        }

        public override void ReceiveCompSignal(string signal)
        {
            base.ReceiveCompSignal(signal);
            if (signal == CompSignals.MinchoCoreDataChange)
            {
                RefreshMinchoAbilities();
            }
        }

        public bool GeneratedCandyRolled;
        private bool active = false;
        public bool Active
        {
            get => active;
            set
            {
                active = value;
                if (!active)
                {
                    minchoCoreGrade = 0;
                    minchoBodyGrade = 0;
                    MinchoCandyValue = 0f;
                    RefreshMinchoAbilities();
                    pawn.Notify_DisabledWorkTypesChanged();
                    pawn.skills.GetSkill(SkillDefOf.Intellectual).passion = Passion.None;
                }
                else
                {
                    minchoCoreGrade = 1;
                    minchoBodyGrade = 1;
                    RefreshMinchoAbilities();
                    pawn.Notify_DisabledWorkTypesChanged();
                    pawn.skills.GetSkill(SkillDefOf.Intellectual).passion = (Passion)intellectualPassion;
                    TrySendIntelTutorialLetter();
                }
                parent.BroadcastCompSignal(CompSignals.MinchoCoreDataChange);
            }
        }

        //数据存档
        public override void PostExposeData()
        {
            base.PostExposeData();
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                PruneExpiredAbilityCooldowns();
            }
            Scribe_Values.Look(ref active, "active", false);
            Scribe_Values.Look(ref GeneratedCandyRolled, "generatedCandyRolled", false);
            Scribe_Values.Look(ref minchoCoreGrade, "minchoCoreGrade", 0);
            Scribe_Values.Look(ref minchoBodyGrade, "minchoBodyGrade", 0);
            Scribe_Defs.Look(ref currentCandyType, "currentCandyType");
            Scribe_Values.Look(ref minchoCandyValue, "minchoCandyValue", 0);
            Scribe_Values.Look(ref intellectualPassion, "intellectualPassion", 1);
            Scribe_Values.Look(ref showAbilityGizmos, "showAbilityGizmos", true);
            Scribe_Collections.Look(ref savedAbilityCooldownUntilTick, "savedAbilityCooldownUntilTick", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref savedAbilityCharges, "savedAbilityCharges", LookMode.Value, LookMode.Value);
            savedAbilityCharges ??= new();
            Scribe_Values.Look(ref hasSavedAmberonShield, "hasSavedAmberonShield", false);
            Scribe_Values.Look(ref savedAmberonShieldEnergy, "savedAmberonShieldEnergy", 0f);
            Scribe_Values.Look(ref savedAmberonShieldTicksToReset, "savedAmberonShieldTicksToReset", -1);
            Scribe_Values.Look(ref hasSavedMannaFairyShield, "hasSavedMannaFairyShield", false);
            Scribe_Values.Look(ref savedMannaFairyShieldEnergy, "savedMannaFairyShieldEnergy", 0f);
            Scribe_Values.Look(ref savedMannaFairyShieldTicksToReset, "savedMannaFairyShieldTicksToReset", -1);
            savedAbilityCooldownUntilTick ??= new Dictionary<string, int>();
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                PruneExpiredAbilityCooldowns();
            }
        }

        //核心等级
        public int MinchoCoreGrade
        {
            get => minchoCoreGrade;
            set
            {
                minchoCoreGrade = Math.Clamp(value, 0, 5);
                parent.BroadcastCompSignal(CompSignals.MinchoCoreDataChange);

            }
        }

        //躯体等级
        public int MinchoBodyGrade
        {
            get => minchoBodyGrade;
            set
            {
                minchoBodyGrade = Math.Clamp(value, 0, 5);
                parent.BroadcastCompSignal(CompSignals.MinchoCoreDataChange);

            }
        }

        //总等级
        public int MinchoTotalGrade => minchoCoreGrade + minchoBodyGrade;

        public void MinchoCoreGradeSet(int value)
        {
            MinchoCoreGrade = value;
            RefreshMinchoAbilities();
        }
        public void MinchoCoreBodySet(int value)
        {
            MinchoBodyGrade = value;
            RefreshMinchoAbilities();
        }
        //当前糖饰种类
        public CandyTypeDef? CurrentCandyType
        {
            get => currentCandyType;
            set
            {
                CandyTypeDef? previous = currentCandyType;
                currentCandyType = value;
                if (previous == MCW_DefOf.LinglonCandy && value != MCW_DefOf.LinglonCandy)
                {
                    RemoveLinglonAmoebaBoonHediff();
                }
                parent.BroadcastCompSignal(CompSignals.MinchoCoreDataChange);
            }
        }

        /// <summary>
        /// 保留原有切换入口，技能状态由刷新逻辑统一保存和恢复。
        /// </summary>
        public void SwitchCandyTypeWithCooldown(CandyTypeDef targetCandy)
        {
            if (targetCandy == null || currentCandyType == targetCandy) return;
            CurrentCandyType = targetCandy;
        }

        private void RemoveLinglonAmoebaBoonHediff()
        {
            var hediffs = pawn?.health?.hediffSet?.hediffs;
            if (hediffs == null) return;
            for (int i = hediffs.Count - 1; i >= 0; i--)
            {
                if (hediffs[i] is HediffWithComps hwc && hwc.GetComp<Abilities.LinglonCandy.HediffComp_LinglonAmoebaBoon>() != null)
                {
                    pawn!.health.RemoveHediff(hwc);
                }
            }
        }

        public void SaveAmberonShieldState(float energy, int ticksToReset)
        {
            hasSavedAmberonShield = true;
            savedAmberonShieldEnergy = energy;
            savedAmberonShieldTicksToReset = ticksToReset;
        }

        public bool TryConsumeAmberonShieldState(out float energy, out int ticksToReset)
        {
            if (!hasSavedAmberonShield)
            {
                energy = 0f;
                ticksToReset = -1;
                return false;
            }
            energy = savedAmberonShieldEnergy;
            ticksToReset = savedAmberonShieldTicksToReset;
            hasSavedAmberonShield = false;
            return true;
        }

        public void SaveMannaFairyShieldState(float energy, int ticksToReset)
        {
            hasSavedMannaFairyShield = true;
            savedMannaFairyShieldEnergy = energy;
            savedMannaFairyShieldTicksToReset = ticksToReset;
        }

        public bool TryConsumeMannaFairyShieldState(out float energy, out int ticksToReset)
        {
            if (!hasSavedMannaFairyShield)
            {
                energy = 0f;
                ticksToReset = -1;
                return false;
            }
            energy = savedMannaFairyShieldEnergy;
            ticksToReset = savedMannaFairyShieldTicksToReset;
            hasSavedMannaFairyShield = false;
            return true;
        }

        private void PruneExpiredAbilityCooldowns()
        {
            savedAbilityCooldownUntilTick ??= new Dictionary<string, int>();
            if (savedAbilityCooldownUntilTick.Count == 0 || Find.TickManager == null) return;
            int now = Find.TickManager.TicksGame;
            List<string>? expired = null;
            foreach (KeyValuePair<string, int> kv in savedAbilityCooldownUntilTick)
            {
                if (kv.Value <= now && !savedAbilityCharges.ContainsKey(kv.Key))
                {
                    expired ??= new List<string>();
                    expired.Add(kv.Key);
                }
            }
            if (expired != null)
            {
                for (int i = 0; i < expired.Count; i++)
                {
                    savedAbilityCooldownUntilTick.Remove(expired[i]);
                }
            }
        }

        //糖果值
        public float MinchoCandyValue
        {
            get => minchoCandyValue;
            set
            {
                minchoCandyValue = Math.Clamp(value, 0f, CurrentMaxCandyValue);
            }
        }

        //当前糖果值上限
        public float CurrentMaxCandyValue => MinchoTotalGrade * 50f;
        public float RecoveryAmountPerTick => CurrentMaxCandyValue / 12000f * GetTempGainFactor();

        /// <summary>
        /// 当前温度下每天的糖果值恢复量。
        ///
        /// 推导：CompTick 每 10 tick 加一次 RecoveryAmountPerTick，
        /// 一天 60000 tick = 6000 次，故
        ///   RecoveryPerDay = CurrentMaxCandyValue / 12000 * temp * 6000
        ///                  = CurrentMaxCandyValue * 0.5 * temp
        /// 即基础每天恢复上限的 50%，再乘温度系数。
        /// </summary>
        public float RecoveryPerDay => CurrentMaxCandyValue * 0.5f * GetTempGainFactor();

        //获取温度增益系数
        public float GetTempGainFactor()
        {
            if (!pawn.Spawned) return 1f;
            float t = pawn.AmbientTemperature;
            if (t < -50f) return 3f;
            if (t < -30f) return 2f;
            if (t < -15f) return 1.5f;
            if (t < 0f) return 1.2f;
            return 1f;
        }

        public override void CompTick()
        {
            if(!active) return;

            //每10tick回复糖果值，总数值为每天回复当前糖果值上限的50%
            if (pawn.IsHashIntervalTick(10))
            {
                if (MinchoCandyValue < CurrentMaxCandyValue)
                {
                    MinchoCandyValue += RecoveryAmountPerTick;
                }
            }
        }

        /// <summary>
        /// 首次成为智慧珉巧且已在玩家殖民地时，弹一次「智慧珉巧成长指南」。
        ///
        /// 放在 tick 里而不是塞进 Active 的 setter，原因：Active 可能在该 pawn
        /// 尚未生成、派系尚未确定时被置位（例如开局场景的 Notify_PawnGenerated）。
        /// 等它真正出现在玩家地图上再弹，既能覆盖全部诞生路径，也不会在
        /// 生成流程中对 LetterStack 做操作。
        /// </summary>
        private void TrySendIntelTutorialLetter()
        {
            if (!pawn.Spawned || pawn.Faction != Faction.OfPlayer)
            {
                return;
            }
            Find.LetterStack.ReceiveLetter(
                "MinchoCandyWars.Ability.Inteled".Translate(),
                "MinchoCandyWars.Ability.InteledDesc".Translate(),
                LetterDefOf.PositiveEvent,
                pawn);
        }

        /// <summary>
        /// 根据当前状态同步 Mincho 技能的赋予/移除：满足条件则添加，不满足则删除。
        /// 切离前保存剩余冷却；切换糖饰时新切入技能按自身正常冷却进入 CD（并与残留 CD 取较大值）。
        /// </summary>
        private void SaveAbilityState(Ability ability, int now)
        {
            string key = ability.def.defName;
            if (ability.UsesCharges) savedAbilityCharges[key] = ability.RemainingCharges;
            else savedAbilityCharges.Remove(key);

            int remaining = ability.CooldownTicksRemaining;
            if (remaining > 0 || (ability.UsesCharges && ability.OnCooldown))
                savedAbilityCooldownUntilTick[key] = now + remaining;
            else
                savedAbilityCooldownUntilTick.Remove(key);
        }

        private void RestoreAbilityState(Ability ability, int now)
        {
            string key = ability.def.defName;
            bool timed = savedAbilityCooldownUntilTick.Remove(key, out int until);
            bool charged = savedAbilityCharges.Remove(key, out int charges) && ability.UsesCharges;
            if (charged)
            {
                charges = Math.Clamp(charges, 0, ability.maxCharges);
                // 每次到期只补一发，离开糖饰期间已经走完的周期也要结算。
                if (timed && ability.def.cooldownPerCharge)
                {
                    while (until <= now && charges < ability.maxCharges)
                    {
                        if (++charges == ability.maxCharges) break;
                        until += Math.Max(1, ability.def.cooldownTicksRange.RandomInRange);
                    }
                }
                else if (timed && until <= now) charges = ability.maxCharges;
            }
            if (timed && until > now) ability.StartCooldown(until - now);
            // 1.7 StartCooldown 对整组充能会写满 charges，最后再还原实际数量。
            if (charged) ability.RemainingCharges = charges;
        }

        private void RefreshMinchoAbilities()
        {
            SyncCandyDecorationRender();

            if (pawn.abilities == null)
            {
                return;
            }

            savedAbilityCooldownUntilTick ??= new Dictionary<string, int>();
            int now = Find.TickManager?.TicksGame ?? 0;

            foreach (AbilityDef abilityDef in DefDataPreloading.MinchoCandyAbilityDefs)
            {
                MinchoAbilityDefModExtension? extension = abilityDef.GetModExtension<MinchoAbilityDefModExtension>();
                if (extension == null) continue;

                bool shouldHave = extension.IsAvailableFor(pawn);
                Ability? existing = pawn.abilities.GetAbility(abilityDef, includeTemporary: false);
                bool hasIt = existing != null;

                if (shouldHave && !hasIt)
                {
                    pawn.abilities.GainAbility(abilityDef);
                    Ability? gained = pawn.abilities.GetAbility(abilityDef, includeTemporary: false);

                    if (gained != null) RestoreAbilityState(gained, now);
                }
                else if (!shouldHave && hasIt)
                {
                    SaveAbilityState(existing!, now);
                    pawn.abilities.RemoveAbility(abilityDef);
                }
            }

            PruneExpiredAbilityCooldowns();
        }

        /// <summary>
        /// 糖饰种类变化时让渲染树重建。
        ///
        /// 糖饰节点由 <see cref="CompRenderNodes"/> 常驻提供，图形由
        /// PawnRenderNode_CandyDecoration.GraphicFor 动态取；
        /// 但切换糖饰不会改变 facing/posture/flags，PawnDrawParms.ShouldRecache 不会触发，
        /// 因此必须显式 SetDirty()：它会重建整棵渲染树并重新构造节点，
        /// GraphicFor 随之再被调用，材质才会更新。
        /// </summary>
        private void SyncCandyDecorationRender()
        {
            if (lastDecorationCandyType == CurrentCandyType)
            {
                return;
            }

            lastDecorationCandyType = CurrentCandyType;
            InvalidateCandyDecorationRenderTree();
        }

        /// <summary>
        /// 让 pawn 的渲染树重建，使糖饰图形立即跟随当前糖饰。
        /// 只在已生成（渲染树已建立）时调用，避免在生成/读档流程中触碰尚未就绪的渲染树。
        /// </summary>
        private void InvalidateCandyDecorationRenderTree()
        {
            if (!pawn.Spawned)
            {
                return;
            }

            pawn.Drawer?.renderer?.renderTree?.SetDirty();
        }

        private List<PawnRenderNode>? renderNodes;

        /// <summary>
        /// 糖饰渲染节点：直接由 comp 提供，不再依赖挂载 hediff。
        ///
        /// PawnRenderNode_CandyDecoration.GraphicFor 在未激活或没有糖饰时返回 null，
        /// 所以节点可以常驻渲染树，切换糖饰只需要 SetDirty 重建即可。
        /// </summary>
        public override List<PawnRenderNode> CompRenderNodes()
        {
            if (Props.renderNodeProperties.NullOrEmpty() || parent is not Pawn renderPawn)
            {
                return base.CompRenderNodes();
            }

            if (renderNodes == null)
            {
                renderNodes = new List<PawnRenderNode>();
                foreach (PawnRenderNodeProperties nodeProps in Props.renderNodeProperties)
                {
                    renderNodes.Add((PawnRenderNode)Activator.CreateInstance(
                        nodeProps.nodeClass, renderPawn, nodeProps, renderPawn.Drawer.renderer.renderTree)!);
                }
            }

            return renderNodes;
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if(active)
            {
                yield return new Gizmos.MinchoCandyGizmo(pawn, this);
            }

            if (SettingUtility.IsDebugMode())
            {
                yield return new Command_Action
                {
                    defaultLabel = "MinchoCandyWars.Dev.Core.ChangeOrnament".Translate(),
                    action = delegate
                    {
                        List<FloatMenuOption> options = new List<FloatMenuOption>();

                        foreach (CandyTypeDef candyTypeDef in DefDatabase<CandyTypeDef>.AllDefs)
                        {
                            CandyTypeDef localCandyTypeDef = candyTypeDef;
                            string label = candyTypeDef.defName;
                            if (candyTypeDef == CurrentCandyType)
                            {
                                label += "MinchoCandyWars.Dev.Core.Current".Translate();
                            }
                            FloatMenuOption option = new FloatMenuOption(
                                label,
                                delegate
                                {
                                    CurrentCandyType = localCandyTypeDef;
                                }
                            );
                            if (candyTypeDef == CurrentCandyType)
                            {
                                option.Disabled = true;
                            }
                            options.Add(option);
                        }

                        Find.WindowStack.Add(new FloatMenu(options));
                    }
                };
                yield return new Command_Action
                {
                    defaultLabel = "MinchoCandyWars.Dev.Core.CoreLevel".Translate(),
                    action = delegate
                    {
                        MinchoCoreGrade += 1;
                    }
                };
                yield return new Command_Action
                {
                    defaultLabel = "MinchoCandyWars.Dev.Core.BodyLevel".Translate(),
                    action = delegate
                    {
                        MinchoBodyGrade += 1;
                    }
                };
                yield return new Command_Action
                {
                    defaultLabel = "MinchoCandyWars.Dev.Core.AddChill".Translate(),
                    action = delegate
                    {
                        MinchoCandyValue += 100f;
                    }
                };

                yield return new Command_Action
                {
                    defaultLabel = "MinchoCandyWars.Dev.Core.MaxOut".Translate(),
                    action = delegate
                    {
                        Active = true;
                        MinchoCoreGrade = 5;
                        MinchoBodyGrade = 5;
                        MinchoCandyValue = CurrentMaxCandyValue;
                    }
                };
                yield return new Command_Action
                {
                    defaultLabel = "MinchoCandyWars.Dev.Core.Reset".Translate(),
                    action = delegate
                    {
                        Active = false;
                        MinchoCoreGrade = 0;
                        MinchoBodyGrade = 0;
                        MinchoCandyValue = 0f;
                    }
                };
                yield return new Command_Action
                {
                    defaultLabel = "MinchoCandyWars.Dev.Core.ToggleActive".Translate(),
                    action = delegate
                    {
                        Active = !Active;
                    }
                };
            }
        }

        private static FieldInfo fi_Pawn_cachedDisabledWorkTypesPermanent = typeof(Pawn).GetField("cachedDisabledWorkTypesPermanent", BindingFlags.NonPublic | BindingFlags.Instance)!;
        private static FieldInfo fi_Pawn_cachedDisabledWorkTypes = typeof(Pawn).GetField("cachedDisabledWorkTypes", BindingFlags.NonPublic | BindingFlags.Instance)!;
        public void TryRemoveDisabledWorkTypes()
        {
            if (!active) return;
            ((List<WorkTypeDef>)fi_Pawn_cachedDisabledWorkTypesPermanent.GetValue(pawn)!)?.RemoveAll(x=>(x.workTags & WorkTags.Intellectual) != 0);
            ((List<WorkTypeDef>)fi_Pawn_cachedDisabledWorkTypes.GetValue(pawn)!)?.RemoveAll(x => (x.workTags & WorkTags.Intellectual) != 0);
        }
        //public void RefreshDisabledWorkTypes()
        //{
        //    fi_Pawn_cachedDisabledWorkTypesPermanent.SetValue(pawn, null);
        //    fi_Pawn_cachedDisabledWorkTypes.SetValue(pawn, null);
        //}
    }

    public class CompProperties_MinchoCore : CompProperties
    {
        /// <summary>糖饰的渲染节点（原先挂在 HediffDef 上）。</summary>
        public List<PawnRenderNodeProperties> renderNodeProperties = new List<PawnRenderNodeProperties>();

        public CompProperties_MinchoCore()
        {
            this.compClass = typeof(CompMinchoCore);
        }

    }
}
