using System;
using System.Collections.Generic;
using System.Linq;
using MinchoCandyWars.QuestStory;
using MinchoCandyWars.StellarisEvent;
using Verse;

namespace MinchoCandyWars.Compat.Raven;

// 1.7 先处理靠后的加载目录，FirstBatch 可能随后替换整个问候事件。
// 在全部 XML 补丁生效后检查一次，从联动模板补回丢失的入口。
[StaticConstructorOnStartup]
internal static class RavenAllianceGreeting
{
    static RavenAllianceGreeting()
    {
        if (!RavenCompatUtility.IsRavenActive) return;
        const string key = "MinchoCandyWars.Raven.Cooling.Entry";
        var greeting = DefDatabase<StellarisEventDef>.GetNamedSilentFail("MCW_Event_AllianceGreeting");
        if (greeting == null || greeting.options.Any(o => o.label == key)) return;

        var template = DefDatabase<StellarisEventDef>.GetNamedSilentFail("MCW_Event_RavenCoolingTrade");
        var entry = template?.options.FirstOrDefault(o => o.label == key);
        if (entry != null) greeting.options.Add(entry);
    }
}

internal static class RavenDailyChatHook
{
    // 键前缀同时用作永久话题 ID。四位角色共享选项拓扑，节点号只在本页内有效。
    private static string? TopicFor(int role) => role switch
    {
        0 => "MinchoCandyWars.Raven.Chat.Qinxin.01",
        3 => "MinchoCandyWars.Raven.Chat.Mecha.01",
        2 => "MinchoCandyWars.Raven.Chat.Nectar.01",
        5 => "MinchoCandyWars.Raven.Chat.Linglon.01",
        _ => null
    };

    private static readonly GalgameChoice[][] Branches =
    [
        [new("N0C0", 1, 0), new("N0C1", 2, 0)],
        [new("N1C0", 3, 0), new("N1C1", 4, 0)],
        [new("N2C0", 3, 0), new("N2C1", 4, 0)],
        [],
        []
    ];

    private static int CurrentGameDay => Find.TickManager.TicksGame / 60000;

    internal static bool HasTopic(int role) => TopicFor(role) != null;

    internal static bool HasUnreadTopic(int role) =>
        TopicFor(role) is { } topicId && Story.Current is { } story &&
        !story.Raven.HasReadChatTopic(topicId, CurrentGameDay);

    internal static void AppendChoice(int role, List<(string, Action)> choices)
    {
        if (TopicFor(role) is not { } topicId || Story.Current is not { } story) return;

        string title = (topicId + ".Title").Translate().RawText;
        if (story.Raven.HasReadChatTopic(topicId, CurrentGameDay))
            title = "MinchoCandyWars.Chat.ReplayPrefix".Translate().RawText + title;

        choices.Add((title, () =>
        {
            var window = Find.WindowStack.Windows.OfType<StellarisEventWindow>().LastOrDefault();
            if (window == null || Story.Current != story || !StoryCampaign.CanTalk(role)) return;

            ShowNode(window, role, topicId, 0);
            story.Raven.MarkChatTopicRead(topicId, CurrentGameDay);
        }));
    }

    private static void ShowNode(StellarisEventWindow window, int role, string topicId, int node)
    {
        var choices = new List<(string, Action)>();
        foreach (var choice in Branches[node])
        {
            string label = (topicId + "." + choice.Label).Translate().RawText;
            choices.Add((label, () => ShowNode(window, role, topicId, choice.NextNode)));
        }

        if (choices.Count == 0)
        {
            choices.Add(("MinchoCandyWars.Chat.Another".Translate().RawText, () => ConversationPages.Topics(role)));
            choices.Add(("MinchoCandyWars.Chat.Switch".Translate().RawText, ConversationPages.Hub));
            choices.Add(("MinchoCandyWars.Chat.EndCall".Translate().RawText, () => window.Close()));
        }

        window.ShowConversation(
            CharacterData.DisplayName(role),
            $"{topicId}.N{node}".Translate().RawText,
            CharacterData.Portraits[role],
            choices);
    }
}
