#nullable disable
using MinchoCandyWars.StellarisEvent;
using Verse;

namespace MinchoCandyWars.QuestStory;

public static class Relations
{
    private const string FriendshipFlag = "MCW_Story_AllianceFriendship";

    public static int Number => StoryFlags.GetInt(FriendshipFlag, 0);
    public static string Value => Number.ToString();

    public static void Adjust(int amount)
    {
        if (amount != 0)
            StoryFlags.SetInt(FriendshipFlag, Math.Clamp(Number + amount, 0, 100));
    }

    public static string Summary => "MinchoCandyWars.AllianceContact.GoodwillSummary".Translate(Value);
}

public sealed class Trigger_AllianceFriendship : StellarisEventTrigger
{
    public int minGoodwill;

    public override bool CanTrigger() => Relations.Number >= minGoodwill;
}

public sealed class Effect_AdjustAllianceFriendship : StellarisEventEffect
{
    public int goodwillDelta;

    public override void Execute() => Relations.Adjust(goodwillDelta);
}
