using System.Collections.Generic;
using Verse;

namespace MinchoCandyWars.Compat.Raven;

public sealed class RavenSaveState : IExposable
{
    private HashSet<string> readTopics = new();

    public int ChatDay { get; private set; } = -1;
    public bool CoolingDelivered { get; set; }
    public RavenCoolingSettlement? CoolingSettlement { get; set; }
    public bool SkiLetterIssued { get; private set; }
    public bool SkiObservationResolved { get; private set; }
    public int LastSkiCheckDay { get; private set; } = -1;

    public bool IsDefault =>
        ChatDay < 0 && (readTopics == null || readTopics.Count == 0) &&
        !CoolingDelivered && CoolingSettlement == null &&
        !SkiLetterIssued && !SkiObservationResolved && LastSkiCheckDay < 0;

    public bool HasReadChatTopic(string topicId, int gameDay) =>
        gameDay == ChatDay && readTopics.Contains(topicId);

    public void MarkChatTopicRead(string topicId, int gameDay)
    {
        if (gameDay != ChatDay)
        {
            readTopics.Clear();
            ChatDay = gameDay;
        }
        readTopics.Add(topicId);
    }

    public bool TryBeginSkiDayCheck(int gameDay)
    {
        if (gameDay < 0 || gameDay == LastSkiCheckDay) return false;
        LastSkiCheckDay = gameDay;
        return true;
    }

    public void MarkSkiLetterIssued() => SkiLetterIssued = true;

    public void ResolveSkiObservation()
    {
        SkiLetterIssued = true;
        SkiObservationResolved = true;
    }

    public void ExposeData()
    {
        int chatDay = ChatDay;
        bool delivered = CoolingDelivered;
        var settlement = CoolingSettlement;
        bool issued = SkiLetterIssued;
        bool resolved = SkiObservationResolved;
        int checkDay = LastSkiCheckDay;

        Scribe_Values.Look(ref chatDay, "chatDay", -1);
        Scribe_Collections.Look(ref readTopics, "readTopics", LookMode.Value);
        Scribe_Values.Look(ref delivered, "coolingDelivered");
        Scribe_Deep.Look(ref settlement, "coolingSettlement");
        Scribe_Values.Look(ref issued, "skiLetterIssued");
        Scribe_Values.Look(ref resolved, "skiObservationResolved");
        Scribe_Values.Look(ref checkDay, "lastSkiCheckDay", -1);

        if (Scribe.mode != LoadSaveMode.LoadingVars) return;
        ChatDay = chatDay;
        readTopics ??= new();
        CoolingDelivered = delivered;
        CoolingSettlement = settlement;
        SkiLetterIssued = issued || resolved;
        SkiObservationResolved = resolved;
        LastSkiCheckDay = checkDay;
    }
}

// 只持久化结算结果和显示文本，卸载渡鸦后无需解析外部 Def 或派系引用。
public sealed class RavenCoolingSettlement : IExposable
{
    public RavenCoolingReward Reward { get; set; }
    public bool DropConfirmed { get; set; }
    public bool IsRavenMetal { get; set; }
    public string? StuffLabel { get; set; }
    public bool SupplyFallback { get; set; }
    public GoodwillResult? DiplomacyResult { get; set; }
    public int RavenDelta { get; set; }
    public int? AllianceBefore { get; set; }
    public int? AllianceTarget { get; set; }
    public int? AllianceAfter { get; set; }

    public void ExposeData()
    {
        var reward = Reward;
        bool dropConfirmed = DropConfirmed;
        bool isRavenMetal = IsRavenMetal;
        string? stuffLabel = StuffLabel;
        bool supplyFallback = SupplyFallback;
        int ravenDelta = RavenDelta;

        Scribe_Values.Look(ref reward, "reward");
        Scribe_Values.Look(ref dropConfirmed, "dropConfirmed");
        Scribe_Values.Look(ref isRavenMetal, "isRavenMetal");
        Scribe_Values.Look(ref stuffLabel, "stuffLabel");
        Scribe_Values.Look(ref supplyFallback, "supplyFallback");
        Scribe_Values.Look(ref ravenDelta, "ravenDelta");

        // 0 和枚举首项都是有效结果，须与尚未执行的步骤区分。
        bool hasDiplomacyResult = DiplomacyResult.HasValue;
        GoodwillResult diplomacyResult = DiplomacyResult.GetValueOrDefault();
        bool hasAllianceBefore = AllianceBefore.HasValue;
        int allianceBefore = AllianceBefore.GetValueOrDefault();
        bool hasAllianceTarget = AllianceTarget.HasValue;
        int allianceTarget = AllianceTarget.GetValueOrDefault();
        bool hasAllianceAfter = AllianceAfter.HasValue;
        int allianceAfter = AllianceAfter.GetValueOrDefault();

        Scribe_Values.Look(ref hasDiplomacyResult, "hasDiplomacyResult");
        Scribe_Values.Look(ref diplomacyResult, "diplomacyResult");
        Scribe_Values.Look(ref hasAllianceBefore, "hasAllianceBefore");
        Scribe_Values.Look(ref allianceBefore, "allianceBefore");
        Scribe_Values.Look(ref hasAllianceTarget, "hasAllianceTarget");
        Scribe_Values.Look(ref allianceTarget, "allianceTarget");
        Scribe_Values.Look(ref hasAllianceAfter, "hasAllianceAfter");
        Scribe_Values.Look(ref allianceAfter, "allianceAfter");

        if (Scribe.mode != LoadSaveMode.LoadingVars) return;
        Reward = reward;
        DropConfirmed = dropConfirmed;
        IsRavenMetal = isRavenMetal;
        StuffLabel = stuffLabel;
        SupplyFallback = supplyFallback;
        RavenDelta = ravenDelta;
        DiplomacyResult = hasDiplomacyResult ? diplomacyResult : null;
        AllianceBefore = hasAllianceBefore ? allianceBefore : null;
        AllianceTarget = hasAllianceTarget ? allianceTarget : null;
        AllianceAfter = hasAllianceAfter ? allianceAfter : null;
    }
}
