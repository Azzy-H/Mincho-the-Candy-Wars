#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using MinchoCandyWars.StellarisEvent;
using RimWorld;
using Verse;

namespace MinchoCandyWars.QuestStory;

// 聊天页面只展示对话与送礼互动，不发送剧情信件，也不反复触发任务事件。
static class ConversationPages
{
    static StellarisEventWindow Window => Find.WindowStack.Windows.OfType<StellarisEventWindow>().Last();

    static void Page(int role, string text, string portraitOverride = null, params (string, Action)[] choices) =>
        Window.ShowConversation(
            CharacterData.DisplayName(role) + "MinchoCandyWars.Invite.Affinity".Translate(StoryCampaign.Affinity(role)).RawText,
            text,
            portraitOverride ?? CharacterData.Portraits[role],
            choices);

    public static void Hub()
    {
        var choices = new List<(string, Action)>();
        var statusLines = new List<string>();

        for (int i = 0; i < CharacterData.Names.Length; i++)
        {
            int role = i;
            string name = CharacterData.DisplayName(role);
            int aff = StoryCampaign.Affinity(role);
            if (!StoryCampaign.CanTalk(role))
            {
                statusLines.Add($"{name}: {"MinchoCandyWars.Chat.Unavailable".Translate().RawText}");
                continue;
            }
            int chatRem = StoryCampaign.ChatRemaining(role);
            int giftRem = Gifts.AllianceJoined ? Gifts.Remaining(role) : 0;
            string tag = aff >= 100
                ? ("MinchoCandyWars.Chat.TagMax".TryTranslate(out var tm) ? tm.RawText : "♥ 已满")
                : aff >= GalgameChats.IntimateAffinityThreshold
                    ? ("MinchoCandyWars.Chat.TagIntimate".TryTranslate(out var ti) ? ti.RawText : "♥ 亲密")
                    : "";
            string statusFmt = "MinchoCandyWars.Chat.HubStatusLine".TryTranslate(out var hs)
                ? string.Format(hs.RawText, name, aff, tag, chatRem, giftRem, Gifts.DailyLimitPerRole)
                : $"{name}（好感 {aff}/100 {tag}）：今日聊天 {chatRem}/5 · 赠礼 {giftRem}/{Gifts.DailyLimitPerRole}";
            statusLines.Add(statusFmt);
            string roleBtn = "MinchoCandyWars.Chat.HubRoleBtn".TryTranslate(out var hb)
                ? string.Format(hb.RawText, name, aff)
                : $"{name}（好感 {aff}/100）";
            choices.Add((roleBtn, () => Topics(role)));
        }

        choices.Add(("MinchoCandyWars.Chat.ReturnAlliance".Translate().RawText, () => Window.ReturnToEvent()));
        choices.Add(("MinchoCandyWars.Chat.EndCall".Translate().RawText, () => Window.Close()));

        string hubIntro = "MinchoCandyWars.Chat.Hub".Translate().RawText + "\n\n" + string.Join("\n", statusLines);
        Page(0, hubIntro, CharacterData.Portraits[0], choices.ToArray());
    }

    static void AddGiftChoice(int role, List<(string, Action)> choices)
    {
        if (!Gifts.CanGift(role)) return;
        int remaining = Gifts.Remaining(role);
        string label = "MinchoCandyWars.Gift.RoleButton".TryTranslate(out var gb)
            ? string.Format(gb.RawText, remaining, Gifts.DailyLimitPerRole)
            : $"赠送专属礼物（今日剩余 {remaining}/{Gifts.DailyLimitPerRole}）";
        choices.Add((label, () => Gifts.OpenForRole(role, returnToTopics: true)));
    }

    public static void Topics(int role)
    {
        if (!StoryCampaign.CanTalk(role))
        {
            Page(role, "MinchoCandyWars.Chat.Unavailable".Translate().RawText, null,
                ("MinchoCandyWars.Chat.Back".Translate().RawText, Hub));
            return;
        }

        int aff = StoryCampaign.Affinity(role);
        int chatRem = StoryCampaign.ChatRemaining(role);
        var scenes = GalgameChats.All[role];

        var choices = new List<(string, Action)>();
        var unreadIds = new List<int>();
        var readIds = new List<int>();

        for (int i = 0; i < scenes.Length; i++)
        {
            if (aff < scenes[i].MinAffinity) continue;
            if (StoryCampaign.HasReadTopic(role, i)) readIds.Add(i);
            else unreadIds.Add(i);
        }

        // 展示未聊过的新话题（每天可聊 5 次）
        if (chatRem > 0)
        {
            // 联动重温、普通重温、赠礼同时出现时也需预留一格，首屏最多 8 项。
            bool reserveRavenSlot = Compat.Raven.RavenCompatUtility.IsRavenActive &&
                (Compat.Raven.RavenDailyChatHook.HasUnreadTopic(role) ||
                 (readIds.Count > 0 && Gifts.AllianceJoined && Compat.Raven.RavenDailyChatHook.HasTopic(role)));
            var shown = unreadIds.Where(id => scenes[id].MinAffinity >= GalgameChats.IntimateAffinityThreshold)
                .Concat(unreadIds.Where(id => scenes[id].MinAffinity < GalgameChats.IntimateAffinityThreshold))
                .Take(reserveRavenSlot ? 3 : 4)
                .ToList();

            foreach (int id in shown)
            {
                int sceneId = id;
                string title = GalgameChats.Tr(role, sceneId, "Title", scenes[sceneId].Title);
                choices.Add((title, () => StartScene(role, sceneId, isReplay: false)));
            }
        }

        AddGiftChoice(role, choices);
        if (Compat.Raven.RavenCompatUtility.IsRavenActive) Compat.Raven.RavenDailyChatHook.AppendChoice(role, choices);

        // 重温已聊话题（不消耗次数，可随时体验其他 Galgame 分支）
        if (readIds.Count > 0)
        {
            string replayBtn = "MinchoCandyWars.Chat.ReplayMenu".TryTranslate(out var rb)
                ? rb.RawText
                : $"重温今日已聊话题（{readIds.Count}）";
            choices.Add((replayBtn, () => ReplayMenu(role, readIds)));
        }

        choices.Add(("MinchoCandyWars.Chat.Switch".Translate().RawText, Hub));
        choices.Add(("MinchoCandyWars.Chat.EndCall".Translate().RawText, () => Window.Close()));

        string greeting = $"MinchoCandyWars.Chat.Greeting.{role}".TryTranslate(out var translated)
            ? $"{CharacterData.DisplayName(role)}: {translated.RawText}"
            : CharacterChats.Greetings[role];

        string hint = chatRem == 0
            ? "\n\n" + ("MinchoCandyWars.Chat.TodayDoneHint".TryTranslate(out var td)
                ? td.RawText
                : "（今天和她聊得很尽兴了，明天再来解锁新聊天次数吧；仍可赠送礼物或重温分支。）")
            : "";
        if (aff < GalgameChats.IntimateAffinityThreshold)
            hint += "\n" + ("MinchoCandyWars.Chat.IntimateUnlockHint".TryTranslate(out var iu)
                ? string.Format(iu.RawText, GalgameChats.IntimateAffinityThreshold)
                : $"（个人好感度达到 {GalgameChats.IntimateAffinityThreshold} 后，将解锁 ♥ 专属亲密剧情；满 100 且终局胜利后可邀请她常驻殖民地。）");

        Page(role, greeting + hint, null, choices.ToArray());
    }

    static void ReplayMenu(int role, List<int> readIds)
    {
        var scenes = GalgameChats.All[role];
        var choices = new List<(string, Action)>();
        string replayPrefix = "MinchoCandyWars.Chat.ReplayPrefix".TryTranslate(out var rp) ? rp.RawText : "[重温] ";
        foreach (int id in readIds)
        {
            int sceneId = id;
            string title = GalgameChats.Tr(role, sceneId, "Title", scenes[sceneId].Title);
            choices.Add(($"{replayPrefix}{title}", () => StartScene(role, sceneId, isReplay: true)));
        }
        choices.Add(("MinchoCandyWars.Chat.Back".Translate().RawText, () => Topics(role)));
        string replayIntro = "MinchoCandyWars.Chat.ReplayIntro".TryTranslate(out var ri)
            ? ri.RawText
            : "选择一段已经聊过的话题重温（可尝试不同选项分支，不消耗今日聊天次数，也不重复加好感）。";
        Page(role, replayIntro, null, choices.ToArray());
    }

    static void StartScene(int role, int sceneId, bool isReplay)
    {
        if (!isReplay)
        {
            if (!StoryCampaign.TryChat(role, sceneId))
            {
                Topics(role);
                return;
            }
        }
        ShowNode(role, sceneId, 0, isReplay, bonusNote: null);
    }

    static void ShowNode(int role, int sceneId, int nodeIdx, bool isReplay, string bonusNote)
    {
        var scene = GalgameChats.All[role][sceneId];
        var node = scene.Nodes[nodeIdx];
        string body = GalgameChats.Tr(role, sceneId, $"N{nodeIdx}", node.Text);
        if (!string.IsNullOrEmpty(bonusNote))
            body = $"{body}\n\n{bonusNote}";

        if (node.Choices == null || node.Choices.Length == 0)
        {
            var endChoices = new List<(string, Action)> { ("MinchoCandyWars.Chat.Another".Translate().RawText, () => Topics(role)) };
            AddGiftChoice(role, endChoices);
            endChoices.Add(("MinchoCandyWars.Chat.Switch".Translate().RawText, Hub));
            endChoices.Add(("MinchoCandyWars.Chat.EndCall".Translate().RawText, () => Window.Close()));
            Page(role, body, node.Portrait, endChoices.ToArray());
            return;
        }

        var choices = new List<(string, Action)>();
        for (int i = 0; i < node.Choices.Length; i++)
        {
            int cIdx = i;
            var c = node.Choices[cIdx];
            string label = GalgameChats.Tr(role, sceneId, $"N{nodeIdx}C{cIdx}", c.Label);
            choices.Add((label, () =>
            {
                string note = null;
                if (!isReplay && c.AffinityBonus > 0)
                {
                    int before = StoryCampaign.Affinity(role);
                    StoryCampaign.AddAffinity(role, c.AffinityBonus);
                    int after = StoryCampaign.Affinity(role);
                    if (after > before)
                        note = "MinchoCandyWars.Chat.BranchAffinityGain".TryTranslate(out var ba)
                            ? string.Format(ba.RawText, CharacterData.DisplayName(role), after - before, after)
                            : $"（{CharacterData.DisplayName(role)}很开心 · 好感度 +{after - before} → {after}/100）";
                }
                ShowNode(role, sceneId, c.NextNode, isReplay, note);
            }));
        }

        Page(role, body, node.Portrait, choices.ToArray());
    }

    public static void Reply(int role, int index)
    {
        Topics(role);
    }
}

public class DeliveryAvailable : StellarisEventTrigger
{
    public override bool CanTrigger() => Find.QuestManager.QuestsListForReading.Any(q =>
        q.id == Story.Current.State.ActiveQuest && q.State == QuestState.Ongoing &&
        q.PartsListForReading.OfType<DeliveryPart>().Any(p => Find.TickManager.TicksGame < p.Deadline));
}

public class ContactAvailable : StellarisEventTrigger
{
    public string operation;
    public override bool CanTrigger() => operation switch
    {
        "invite" => Enumerable.Range(0, CharacterData.Names.Length).Any(Invitations.CanInvite),
        // 只要加入同盟，送礼入口永远可用（即使同盟总友好度已满 100，仍可给个人送礼攒个人好感）
        "gift" => Gifts.AllianceJoined,
        _ => false
    };
}
