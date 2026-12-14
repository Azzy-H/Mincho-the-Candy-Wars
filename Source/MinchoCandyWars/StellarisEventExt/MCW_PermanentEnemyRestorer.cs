using RimWorld;
using System.Collections.Generic;
using Verse;

namespace MinchoCandyWars.StellarisEvent
{
    /// <summary>
    /// 读档 / 重启游戏后重新施加"永久敌对"派系状态。
    ///
    /// 背景：FactionDef.permanentEnemy 是 Def 上的字段，而 Def 不参与存档 ——
    /// 同一个游戏进程内它一直是改过的值，但重启游戏读档时 Def 会被重新加载，
    /// 改动就丢了，派系会退回成"可以改善关系"。
    ///
    /// Effect_SetFactionRelation 在把某派系设为永久敌对时，会额外写一个
    /// 以 <see cref="Effect_SetFactionRelation.PermanentEnemyFlagPrefix"/> 开头的持久 flag
    /// （持久 flag 是随存档保存的），本组件在进入游戏后读这些 flag 并把 permanentEnemy 重新置为 true。
    ///
    /// 不需要在 XML 里注册 &lt;gameComponents&gt;：RimWorld 会自动实例化
    /// 所有非抽象 GameComponent 子类（Verse.Game.FillComponents）。
    /// </summary>
    public class MCW_PermanentEnemyRestorer : GameComponent
    {
        // Def 跨存档共享，只记录本模组实际覆盖过的值，包括原本就永久敌对的派系。
        private static readonly Dictionary<FactionDef, bool> Originals = new();

        public MCW_PermanentEnemyRestorer(Game game)
        {
            // 在新世界初始化派系关系前，先撤销上一局的覆盖。
            ResetDefs();
        }

        internal static void MarkEnemy(FactionDef def)
        {
            if (!Originals.ContainsKey(def)) Originals.Add(def, def.permanentEnemy);
            def.permanentEnemy = true;
        }

        private static void ResetDefs()
        {
            foreach (var pair in Originals) pair.Key.permanentEnemy = pair.Value;
            Originals.Clear();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.LoadingVars) ResetDefs();
        }

        public override void StartedNewGame() => ApplyAll();

        public override void LoadedGame()
        {
            // 已通关的旧存档可能仍保留公司敌对标记。
            if (QuestStory.Story.Current?.Victory == true) ClearCompanyEnemy();
            ApplyAll();
        }

        internal static void ClearCompanyEnemy() =>
            StellarisEventFlagManager.RemoveFlag(Effect_SetFactionRelation.PermanentEnemyFlagPrefix + "MCW_RecycleCorp_Faction");

        /// <summary>
        /// 扫描所有以永久敌对前缀命名的 flag，恢复对应派系的 permanentEnemy。
        /// </summary>
        public static void ApplyAll()
        {
            ResetDefs();
            const string prefix = Effect_SetFactionRelation.PermanentEnemyFlagPrefix;

            foreach (StellarisEventFlag flag in StellarisEventFlagManager.AllFlags())
            {
                if (flag?.name == null || !flag.boolValue || !flag.name.StartsWith(prefix))
                {
                    continue;
                }

                string defName = flag.name.Substring(prefix.Length);
                FactionDef? def = DefDatabase<FactionDef>.GetNamedSilentFail(defName);
                if (def == null)
                {
                    Log.Warning($"[MCW] MCW_PermanentEnemyRestorer: 找不到 FactionDef '{defName}'（可能 mod 已移除）");
                    continue;
                }

                MarkEnemy(def);
            }
        }
    }
}
