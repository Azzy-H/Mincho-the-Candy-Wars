#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using MinchoCandyWars.StellarisEvent;
using RimWorld;
using Verse;

namespace MinchoCandyWars.QuestStory;

public sealed partial class Story
{
    public List<int> GiftTicks = new(), GiftPoints = new();

    internal int GiftDay
    {
        get => StoryFlags.GetInt("MCW_Story_GiftDay", -1);
        set => StoryFlags.SetInt("MCW_Story_GiftDay", value);
    }

    internal List<int> GiftUsedPerRole = new();

    void GiftsExpose()
    {
        Scribe_Collections.Look(ref GiftTicks, "giftTicks101", LookMode.Value);
        Scribe_Collections.Look(ref GiftPoints, "giftPoints101", LookMode.Value);
        Scribe_Collections.Look(ref GiftUsedPerRole, "giftUsedPerRole", LookMode.Value);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            GiftTicks ??= new();
            GiftPoints ??= new();
            GiftUsedPerRole ??= new();
        }
    }
}

public sealed record GiftOption(string[] Defs, int[] Counts, int AffinityPoints, string ReplyZh, string PortraitOverride = null);

public static class Gifts
{
    public const int DailyLimitPerRole = 2;

    // 六位角色各自的专属喜好清单（按 role 0..5 索引，从日常小礼到心头好）
    public static readonly GiftOption[][] RoleMenus =
    [
        // 0 沁心糖：领袖 / 爱吃甜点与奶茶
        [
            new(["Mincho_Mintchoco"], [120], 3,
                "哇，这么多薄荷冰淇淋！我正愁下午开会嘴巴闲着呢，先藏两盒到抽屉里，别告诉琥珀呀。",
                "Events/Portraits/MCW_Qinxintang_SmileSquint"),
            new(["MCW_Delicious_Cookies"], [30], 4,
                "刚烤好的曲奇香得我都走神了……那我就不客气地先拿一块咯，剩下的分给大家当茶点！",
                "Events/Portraits/MCW_Qinxintang_SmileSquint"),
            new(["MCW_CocoaMilkTea"], [15], 5,
                "居然是可可巧克力奶茶！甜度刚好，喝完这杯感觉连最头疼的排班表都能一口气写完！",
                "Events/Portraits/MCW_Qinxintang_SmileSquint"),
            new(["MCW_QinxinCrown"], [1], 10,
                "诶……这个小王冠是专门给我准备的吗？戴上去好像真的有点领袖架子了。谢谢你，我会好好收着的。",
                "Events/Portraits/MCW_Qinxintang_SmileSquint"),
        ],
        // 1 琥珀糖：前排护盾 / 务实稳重
        [
            new(["Mincho_ChocoStick"], [60], 3,
                "行军口粮吗？正好，执勤时揣几根在口袋里很方便。……谢谢，味道我很喜欢。"),
            new(["MCW_MintChocolateSteel"], [60], 5,
                "这批薄荷巧克力钢成色不错，拿去补强盾牌和掩体正合适。你总是想在前面。"),
            new(["MCW_CookiesShield"], [1], 7,
                "曲奇盾牌？拿在手里比看着还趁手。下次挡火力时，我就用你送的这面。"),
            new(["MCW_TowerShield"], [1], 10,
                "……这么厚实的塔盾，准备起来费了不少功夫吧。收下了。只要我举着它，就没人能伤到你身后的人。"),
        ],
        // 2 甘露糖：医疗 / 料理
        [
            new(["RawRice"], [150], 3,
                "颗粒好饱满的稻米！今晚可以熬一大锅暖呼呼的米粥，伤员们喝了肯定会舒服很多。"),
            new(["MCW_Delicious_Cookies"], [30], 4,
                "好香的曲奇呀，火候掌握得真稳。等查完房，我也想照着你的配方烤一盘试试。"),
            new(["MedicineIndustrial"], [10], 6,
                "太及时了，医务室刚好在盘点常备药。有这些医药兜底，大家出任务我也能安心不少。"),
            new(["MCW_NurseOutfit", "MCW_NurseCap"], [1, 1], 10,
                "连护士服和帽子都帮我配齐了……针脚这么细，穿上去一定很合身。谢谢你一直这么惦记我。"),
        ],
        // 3 千机糖：机械 / 制造
        [
            new(["MCW_MintChocolateSteel"], [60], 4,
                "硬度与导冷性达标。正好拿来做新机械臂的外壳。……谢谢，省了我一趟采买。"),
            new(["ComponentIndustrial"], [6], 5,
                "标准零部件，公差很干净。工作台上的三台样机这下都能接通测试了。"),
            new(["ComponentSpacer"], [2], 8,
                "高级零部件……你居然舍得直接送我。好，等新模块调通了，第一个让你验收。"),
            new(["MCW_HoloVisor"], [1], 10,
                "全息眼罩的光学镜片几乎没有畸变。戴上它看电路图轻松多了。……你挑东西，眼光很准。"),
        ],
        // 4 琉璃糖：近战剑客 / 爱美飒爽
        [
            new(["DevilstrandCloth"], [60], 4,
                "魔菇布，韧性很好，用来缠剑柄或者缝护腕都不怕磨。你送得很实用。"),
            new(["MCW_MW_CandyCane"], [1], 6,
                "这根拐杖糖手感挺轻快，拿来练步法和快招刚刚好。下次切磋，我用它陪你过几招。"),
            new(["MCW_MintChocolateLongsword"], [1], 8,
                "好锋利的薄荷巧克力长剑，重心刚好落在护手前。谢谢你，这把剑我会一直带在身边。"),
            new(["MCW_Qipao"], [1], 10,
                "……给我的旗袍？剪裁很利落，挥剑时下摆也不会碍事。……其实，我也觉得挺好看的。谢谢你。"),
        ],
        // 5 玲珑糖：灵能 / 爱捉弄人
        [
            new(["Mincho_MintCandy"], [60], 3,
                "哟，知道我嘴馋薄荷棒棒糖呀？看在这份心意上，今天就不把你的杯子藏起来啦。"),
            new(["MCW_CocoaMilkTea"], [15], 5,
                "冰冰甜甜的可可奶茶，冥想完来上一杯最解乏了！怎么样，要不要留下来陪我喝一杯？"),
            new(["MCW_Beta_NanoShapingFluid"], [1], 8,
                "连 β 型纳米塑形液都舍得拿出来哄我开心？哼哼，看来我在你心里的分量可不轻嘛。"),
            new(["MCW_GorgeousDress"], [1], 10,
                "哇……这件华装礼服也太精致了吧！既然你都送上门了，那下次同盟茶会，你可得第一个夸我好看哦。"),
        ],
    ];

    static void RefreshDaily()
    {
        var s = Story.Current;
        if (s == null) return;
        int day = Find.TickManager.TicksGame / 60000;
        if (day != s.GiftDay)
        {
            s.GiftDay = day;
            s.GiftUsedPerRole.Clear();
        }
        while (s.GiftUsedPerRole.Count < CharacterData.Names.Length)
            s.GiftUsedPerRole.Add(0);
    }

    public static int Remaining(int role)
    {
        RefreshDaily();
        var s = Story.Current;
        if (s == null || role < 0 || role >= s.GiftUsedPerRole.Count) return 0;
        return Math.Max(0, DailyLimitPerRole - s.GiftUsedPerRole[role]);
    }

    public static string GiftItems(string[] defs, int[] counts) =>
        string.Join(" + ", defs.Select((def, index) =>
        {
            var td = DefDatabase<ThingDef>.GetNamed(def, errorOnFail: false);
            return $"{(td != null ? td.LabelCap.ToString() : def)} ×{counts[index]}";
        }));

    public static bool Eligible(Thing t) =>
        t != null && t.Spawned && !t.IsForbidden(Faction.OfPlayer) && !t.Position.Fogged(t.Map)
        && (t is not Apparel app || !app.WornByCorpse)
        && (t.TryGetComp<CompRottable>() is not { } rot || rot.Stage == RotStage.Fresh)
        && (!t.TryGetQuality(out var q) || q >= QualityCategory.Normal)
        && (!t.def.useHitPoints || t.HitPoints >= t.MaxHitPoints * 0.8f);

    static List<(Thing thing, int count)> Collect(GiftOption opt)
    {
        var map = Find.AnyPlayerHomeMap;
        if (map == null) return null;
        var plan = new List<(Thing, int)>();
        for (int i = 0; i < opt.Defs.Length; i++)
        {
            var def = DefDatabase<ThingDef>.GetNamed(opt.Defs[i], errorOnFail: false);
            if (def == null) return null;
            int left = opt.Counts[i];
            foreach (var t in map.listerThings.ThingsOfDef(def).Where(Eligible))
            {
                int take = Math.Min(left, t.stackCount);
                plan.Add((t, take));
                left -= take;
                if (left == 0) break;
            }
            if (left != 0) return null;
        }
        return plan;
    }

    internal static bool AllianceJoined => StellarisEventFlagManager.GetFlag("MCW_QS1_AllianceJoined")?.boolValue == true;
    internal static bool CanGift(int role) =>
        AllianceJoined && role >= 0 && role < RoleMenus.Length && StoryCampaign.CanTalk(role);

    static int AffinityGain(GiftOption opt, int affinity) => Math.Min(opt.AffinityPoints, Math.Max(0, 100 - affinity));

    // 从同盟联络菜单点“赠送礼物”时弹出选人菜单
    public static void Open()
    {
        if (!AllianceJoined)
        {
            StoryUtility.Letter("MinchoCandyWars.Gift.Title".Translate(), "MinchoCandyWars.Gift.Locked".Translate());
            return;
        }
        var win = Find.WindowStack.Windows.OfType<StellarisEventWindow>().LastOrDefault();
        if (win != null)
        {
            var choices = new List<(string, Action)>();
            for (int i = 0; i < CharacterData.Names.Length; i++)
            {
                int role = i;
                if (!CanGift(role)) continue;
                int aff = StoryCampaign.Affinity(role);
                int rem = Remaining(role);
                choices.Add(("MinchoCandyWars.Gift.HubRoleOption".TryTranslate(out var ho)
                    ? string.Format(ho.RawText, CharacterData.DisplayName(role), aff, rem, DailyLimitPerRole)
                    : $"{CharacterData.DisplayName(role)}（好感 {aff}/100 · 今日可赠 {rem}/{DailyLimitPerRole}）", () => OpenForRole(role, returnToTopics: false)));
            }
            choices.Add(("MinchoCandyWars.Chat.ReturnAlliance".Translate().RawText, () => win.ReturnToEvent()));
            choices.Add(("MinchoCandyWars.Chat.EndCall".Translate().RawText, () => win.Close()));
            win.ShowConversation(
                "MinchoCandyWars.Gift.Title".Translate().RawText,
                "MinchoCandyWars.Gift.PickWho".TryTranslate(out var pick) ? pick.RawText : "想给哪位同盟成员送份礼物？每位成员都有自己偏爱的东西。",
                CharacterData.Portraits[0],
                choices.ToArray());
            return;
        }
        Find.WindowStack.Add(new FloatMenu(CharacterData.Names.Select((name, i) =>
            new FloatMenuOption($"{CharacterData.DisplayName(i)}（{StoryCampaign.Affinity(i)}/100）",
                CanGift(i) ? () => OpenForRole(i, returnToTopics: false) : null)).ToList()));
    }

    // 在角色个人对话界面里直接打开专属赠礼清单（Galgame 式大立绘界面）
    public static void OpenForRole(int role, bool returnToTopics = true)
    {
        if (!CanGift(role)) return;
        var win = Find.WindowStack.Windows.OfType<StellarisEventWindow>().LastOrDefault();
        int rem = Remaining(role);
        int aff = StoryCampaign.Affinity(role);
        var menu = RoleMenus[role];

        if (win == null)
        {
            Find.WindowStack.Add(new FloatMenu(menu.Select((opt, idx) =>
                new FloatMenuOption($"{GiftItems(opt.Defs, opt.Counts)}（+{AffinityGain(opt, aff)} 好感）",
                    () => ConfirmAndGive(role, idx, returnToTopics))).ToList()));
            return;
        }

        var choices = new List<(string, Action)>();
        if (rem > 0)
        {
            for (int i = 0; i < menu.Length; i++)
            {
                int idx = i;
                var opt = menu[idx];
                int gainAff = AffinityGain(opt, aff);
                bool hasStock = Collect(opt) != null;
                string tag = hasStock
                    ? ("MinchoCandyWars.Gift.InStock".TryTranslate(out var s1) ? s1.RawText : "可赠送")
                    : ("MinchoCandyWars.Gift.NoStock".TryTranslate(out var s2) ? s2.RawText : "库存不足");
                string label = "MinchoCandyWars.Gift.ItemOption".TryTranslate(out var io)
                    ? string.Format(io.RawText, GiftItems(opt.Defs, opt.Counts), gainAff, tag)
                    : $"{GiftItems(opt.Defs, opt.Counts)}  [+{gainAff} 好感 · {tag}]";
                choices.Add((label, () => ConfirmAndGive(role, idx, returnToTopics)));
            }
        }

        if (returnToTopics)
            choices.Add(("MinchoCandyWars.Chat.Back".Translate().RawText, () => ConversationPages.Topics(role)));
        else
            choices.Add(("MinchoCandyWars.Chat.ReturnAlliance".Translate().RawText, () => win.ReturnToEvent()));
        choices.Add(("MinchoCandyWars.Chat.EndCall".Translate().RawText, () => win.Close()));

        string header = rem > 0
            ? ("MinchoCandyWars.Gift.RolePrompt".TryTranslate(out var p1)
                ? string.Format(p1.RawText, CharacterData.DisplayName(role), rem, DailyLimitPerRole)
                : $"挑选一份送给{CharacterData.DisplayName(role)}的礼物吧（今日剩余 {rem}/{DailyLimitPerRole} 次）。\n赠礼将直接提升她的个人好感度（不影响同盟友好度）。")
            : ("MinchoCandyWars.Gift.RoleDailyMax".TryTranslate(out var p2)
                ? string.Format(p2.RawText, CharacterData.DisplayName(role))
                : $"今天已经送给{CharacterData.DisplayName(role)}足够多的礼物啦，明天再来吧。");
        if (aff >= 100)
            header += "\n" + ("MinchoCandyWars.Gift.AffinityMaxNote".TryTranslate(out var mx)
                ? mx.RawText
                : "（她的个人好感度已满 100，仍可赠送礼物欣赏她的回应。）");

        win.ShowConversation(
            CharacterData.DisplayName(role) + "MinchoCandyWars.Invite.Affinity".Translate(aff).RawText,
            header,
            CharacterData.Portraits[role],
            choices.ToArray());
    }

    static void ConfirmAndGive(int role, int index, bool returnToTopics)
    {
        if (!CanGift(role)) return;
        var opt = RoleMenus[role][index];
        var plan = Collect(opt);
        var win = Find.WindowStack.Windows.OfType<StellarisEventWindow>().LastOrDefault();

        if (Remaining(role) <= 0 || plan == null)
        {
            string msg = Remaining(role) <= 0
                ? ("MinchoCandyWars.Gift.RoleDailyMax".TryTranslate(out var p2) ? string.Format(p2.RawText, CharacterData.DisplayName(role)) : $"今天已经送给{CharacterData.DisplayName(role)}足够多的礼物了。")
                : ("MinchoCandyWars.Gift.NeedStock".TryTranslate(out var ns) ? string.Format(ns.RawText, GiftItems(opt.Defs, opt.Counts)) : $"殖民地里没有足够的：{GiftItems(opt.Defs, opt.Counts)}（需未禁用、品质一般及以上且耐久 ≥80%）。");
            if (win != null)
            {
                win.ShowConversation(
                    CharacterData.DisplayName(role) + "MinchoCandyWars.Invite.Affinity".Translate(StoryCampaign.Affinity(role)).RawText,
                    msg,
                    CharacterData.Portraits[role],
                    new (string, Action)[] { ("MinchoCandyWars.Chat.Back".Translate().RawText, () => OpenForRole(role, returnToTopics)) });
            }
            else
            {
                StoryUtility.Letter("MinchoCandyWars.Delivery.CannotDeliver".Translate(), msg);
            }
            return;
        }

        bool used = false;
        string itemsText = string.Join("\n", plan.Select(p => $"{p.thing.LabelCap} ×{p.count}"));
        int gainAff = AffinityGain(opt, StoryCampaign.Affinity(role));
        string confirmText = "MinchoCandyWars.Gift.ConfirmRole".TryTranslate(out var cf)
            ? string.Format(cf.RawText, CharacterData.DisplayName(role), itemsText, gainAff)
            : $"确定要把以下物品送给{CharacterData.DisplayName(role)}吗？\n\n{itemsText}\n\n预计提升个人好感度 +{gainAff}（当前 {StoryCampaign.Affinity(role)}/100）";

        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(confirmText, () =>
        {
            if (used || !CanGift(role) || Remaining(role) <= 0) return;
            if (plan.Any(p => !p.thing.Spawned || !Eligible(p.thing) || p.thing.stackCount < p.count)) return;
            used = true;

            foreach (var p in plan) p.thing.SplitOff(p.count).Destroy();

            int beforeAff = StoryCampaign.Affinity(role);
            StoryCampaign.AddAffinity(role, opt.AffinityPoints);
            int afterAff = StoryCampaign.Affinity(role);

            RefreshDaily();
            Story.Current.GiftUsedPerRole[role]++;

            string replyKey = $"MinchoCandyWars.Gift.RoleReply.{role}.{index}";
            string reply = replyKey.TryTranslate(out var tr) ? tr.RawText : opt.ReplyZh;
            string name = CharacterData.DisplayName(role);
            string statusLine = afterAff > beforeAff
                ? "\n\n" + ("MinchoCandyWars.Gift.AffinityGain".TryTranslate(out var ag)
                    ? string.Format(ag.RawText, name, beforeAff, afterAff)
                    : $"（{name}的个人好感度：{beforeAff} → {afterAff}/100）")
                : "\n\n" + ("MinchoCandyWars.Gift.AffinityAlreadyMax".TryTranslate(out var am)
                    ? string.Format(am.RawText, name, afterAff)
                    : $"（{name}的个人好感度已满 {afterAff}/100，但她依然很开心！）");

            string portrait = opt.PortraitOverride ?? CharacterData.Portraits[role];
            var curWin = Find.WindowStack.Windows.OfType<StellarisEventWindow>().LastOrDefault();
            if (curWin != null)
            {
                curWin.ShowConversation(
                    name + "MinchoCandyWars.Invite.Affinity".Translate(afterAff).RawText,
                    $"{name}：{reply}{statusLine}",
                    portrait,
                    new (string, Action)[]
                    {
                        ("MinchoCandyWars.Gift.GiveMore".TryTranslate(out var gm) ? gm.RawText : "继续赠送礼物", () => OpenForRole(role, returnToTopics)),
                        ("MinchoCandyWars.Chat.Another".Translate().RawText, () => ConversationPages.Topics(role)),
                        ("MinchoCandyWars.Chat.EndCall".Translate().RawText, () => curWin.Close())
                    });
            }
            else
            {
                StoryUtility.Letter("MinchoCandyWars.Gift.Accepted".Translate(name), $"{name}：{reply}{statusLine}");
            }
        }));
    }
}
