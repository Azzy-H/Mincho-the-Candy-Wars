using MinchoCandyWars.QuestStory;
using MinchoCandyWars.StellarisEvent;
using RimWorld;
using Verse;

namespace MinchoCandyWars.Compat.Raven;

public sealed class RavenSkiGameComponent : GameComponent
{
    public RavenSkiGameComponent(Game game) { }

    public override void GameComponentTick()
    {
        if (RavenCompatUtility.IsRavenActive)
            RavenSkiObservationEvent.Tick(Find.TickManager.TicksGame);
    }

    public override void LoadedGame()
    {
        if (!RavenCompatUtility.IsRavenActive)
            RavenSkiObservationEvent.RemoveInactiveLetters();
        RavenIceCreamQuest.TryResumePendingSettlement();
    }
}

public sealed class RavenSkiObservationLetter : ChoiceLetter
{
    public override bool CanShowInLetterStack =>
        RavenCompatUtility.IsRavenActive && Current.Game != null && Story.Current?.Raven?.SkiObservationResolved != true;

    public override IEnumerable<DiaOption> Choices
    {
        get
        {
            if (!CanShowInLetterStack || ArchivedOnly)
            {
                yield return Option_Close;
                yield break;
            }
            yield return new DiaOption("MinchoCandyWars.Raven.Ski.Letter.Open".Translate().RawText)
            {
                resolveTree = true,
                action = () => RavenSkiObservationEvent.TryOpen(this)
            };
            // ChoiceLetter.Option_Close removes the letter. Postpone only closes the dialog.
            yield return Option_Postpone;
        }
    }

    public override void OpenLetter()
    {
        if (ArchivedOnly)
        {
            base.OpenLetter();
            return;
        }
        if (RavenSkiObservationEvent.CanOpen(this)) base.OpenLetter();
    }
}

public static class RavenSkiObservationEvent
{
    private const string Key = "MinchoCandyWars.Raven.Ski.";

    internal static bool IsAvailable() =>
        Current.Game != null && RavenCompatUtility.Config is { } config &&
        Story.Current?.Raven is { SkiObservationResolved: false } state &&
        (state.SkiLetterIssued || RavenCompatUtility.EndgameProgress >= config.skiMinEndgameProgress);

    public static void Tick(int ticksGame)
    {
        if (ticksGame % GenDate.TicksPerHour != 0 || !RavenCompatUtility.IsRavenActive ||
            RavenCompatUtility.Config is not { } config ||
            !(RavenCompatUtility.EndgameProgress >= config.skiMinEndgameProgress) ||
            Find.AnyPlayerHomeMap == null || Story.Current?.Raven is not { } state ||
            state.SkiLetterIssued || state.SkiObservationResolved ||
            !state.TryBeginSkiDayCheck(ticksGame / GenDate.TicksPerDay)) return;

        var stack = Find.LetterStack;
        if (stack.LettersListForReading.Any(l => l is RavenSkiObservationLetter))
        {
            state.MarkSkiLetterIssued();
            return;
        }
        var def = RavenCompatUtility.Lookup<LetterDef>(config.skiLetterDefName);
        if (def?.letterClass != typeof(RavenSkiObservationLetter) ||
            EventDef() is not { isSuperEvent: false, options.Count: 2 }) return;

        var letter = LetterMaker.MakeLetter((Key + "Letter.Title").Translate(), (Key + "Letter.Body").Translate(), def);
        stack.ReceiveLetter(letter);
        state.MarkSkiLetterIssued();
    }

    private static StellarisEventDef? EventDef() =>
        RavenCompatUtility.Lookup<StellarisEventDef>(RavenCompatUtility.Config?.skiEventDefName);

    public static bool CanOpen(RavenSkiObservationLetter letter)
    {
        if (Current.Game == null || letter == null) return false;
        if (!letter.CanShowInLetterStack)
        {
            RemoveInactiveLetters();
            return false;
        }
        if (letter.ArchivedOnly || !Find.LetterStack.LettersListForReading.Contains(letter)) return false;
        if (!Find.WindowStack.IsOpen<StellarisEventWindow>() &&
            !Find.WindowStack.IsOpen<StellarisSuperEventWindow>() &&
            string.IsNullOrEmpty(StellarisEventManager.PendingWindowEventDefName)) return true;

        Messages.Message((Key + "Busy").TryTranslate(out var busy) ? busy : (Key + "WindowBusy").Translate(),
            MessageTypeDefOf.RejectInput, false);
        return false;
    }

    public static bool TryOpen(RavenSkiObservationLetter letter)
    {
        if (!CanOpen(letter) || EventDef() is not { isSuperEvent: false, options.Count: 2 } def) return false;
        // Direct construction bypasses the event manager's picture selection and pending window bookkeeping.
        def.SelectRandomPicture();
        def.LoadBackgroundTexture();
        if (def.selectedPicture == null) return false;
        // Let Esc/X dismiss this viewing without consuming the report, even for a forceChoose template.
        Find.WindowStack.Add(new StellarisEventWindow(def) { doCloseX = true, closeOnCancel = true });
        return true;
    }

    internal static void Resolve(bool archive)
    {
        if (!RavenCompatUtility.IsRavenActive || Current.Game == null ||
            Story.Current?.Raven is not { SkiLetterIssued: true, SkiObservationResolved: false } state) return;
        state.ResolveSkiObservation();
        RemoveInactiveLetters();
        Messages.Message((Key + (archive ? "Toast2" : "Toast1")).Translate(), MessageTypeDefOf.NeutralEvent, false);
    }

    public static void RemoveInactiveLetters()
    {
        if (Current.Game == null || Find.LetterStack is not { } stack ||
            (RavenCompatUtility.IsRavenActive && Story.Current?.Raven?.SkiObservationResolved != true)) return;
        foreach (var letter in stack.LettersListForReading.OfType<RavenSkiObservationLetter>().ToArray())
            stack.RemoveLetter(letter);
    }
}
