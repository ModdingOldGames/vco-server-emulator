using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The 0.70 Quest Guide (DlgTaskNavigation, the scroll above the wheel; docs/systems-070.md "Quest Guide") [RE: UILogic_Main]:
/// <list type="bullet">
/// <item>The guide lists the rows of the client table Task_Accepted whose task the client's NewTask.idres knows ([NewTask-g-id]).
/// It reads the second column (State) as a decimal code "D KK 00 G..": D = 1 open / 2 objective done, KK = the tab
/// (11 Main, 12 Branch, 13 Daily, 14 Events; 0 also Branch), two unused digits, G = the guide group (nonzero; [NewTask-G]
/// is the header row). Codes shorter than 6 digits are skipped - the old constant 1 left the guide empty.</item>
/// <item>"ShowNewTask 1 &lt;task&gt; &lt;group&gt;" opens the guide on one offered task (OK sends "NewTaskOk 1 &lt;group&gt;");
/// "ShowNewTask 0" opens the list; "NewTaskFlash &lt;n&gt;" flashes the scroll button. OK on a list row sends
/// "NewTaskOk 0 &lt;group&gt;".</item>
/// </list>
/// The kinds are the server's choice by group title (Daily / holiday events / the profession and story lines).
/// </summary>
public sealed partial class ClientSession
{
    public const int GuideOpen = 1;
    public const int GuideDone = 2;
    public const int GuideMain = 11;
    public const int GuideBranch = 12;
    public const int GuideDaily = 13;
    public const int GuideEvents = 14;
    /// <summary>The profession line (740 "The Birth of New Hero" ...): offered to a new 0.70 character.</summary>
    public const int GuideProfessionGroup = 1;

    /// <summary>The one chat line with the profession task: the profession is optional.</summary>
    public const string ProfessionOptionalPrompt =
        "[Prompt] When you're ready, press Ctrl+S to choose a profession - you can also play without one.";

    private int _guideOffer;

    /// <summary>The task the guide offers (ShowNewTask 1), 0 = none (tests).</summary>
    public int GuideOffer => _guideOffer;

    /// <summary>Tab of a guide group [server]: Daily, holiday events, the profession / guide / story lines as Main, else Branch.</summary>
    public int GuideKind(int group)
    {
        string name = ClientText.GuideGroupName(group);
        if (name.Contains("Daily", StringComparison.OrdinalIgnoreCase)) return GuideDaily;
        if (name.Contains("Christmas", StringComparison.OrdinalIgnoreCase) || name.Contains("Valentine", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Event", StringComparison.OrdinalIgnoreCase) || name.Contains("Festival", StringComparison.OrdinalIgnoreCase)) return GuideEvents;
        if (group == GuideProfessionGroup || name.Contains("Storyline", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Guide", StringComparison.OrdinalIgnoreCase) || name.Contains("Main", StringComparison.OrdinalIgnoreCase)) return GuideMain;
        return GuideBranch;
    }

    /// <summary>
    /// The guide group of a quest of the book, 0 when the client's [NewTask-g-id] with that id is another task: the server's
    /// Athens novice steps 1001-1006 and the prologue 1101-1109 share their ids with the 0.70 NewTask.idres group 100
    /// "Quest Storyline" (1001-1205, guide text only: no Tasks.ini or task.ini entry), so the guide would show "The Birth of New
    /// Hero" or "Stranger" for them (BBO-Wiki crossref, docs/research/bbo-wiki-crossref-quests.md). A quest is the guide's
    /// when the book built it from the 0.70 journal or NewTask.idres (its Source names them) [server].
    /// </summary>
    public int GuideGroupOf(int id)
    {
        int group = ClientText.GuideGroup(id);
        if (group <= 0) return 0;
        QuestDefinition? quest = QuestBook.Find(id);
        return quest == null || quest.Source.Contains("NewTask", StringComparison.Ordinal) || quest.Source.Contains("Tasks.ini", StringComparison.Ordinal) ? group : 0;
    }

    /// <summary>The State column of a Task_Accepted row: the guide code on 0.70 for tasks the guide knows, else 1.</summary>
    public int TaskAcceptedState(QuestProgress progress)
    {
        int group = IsV070 ? GuideGroupOf(progress.Id) : 0;
        if (group <= 0) return 1;
        QuestDefinition? quest = QuestBook.Find(progress.Id);
        int state = quest != null && QuestSatisfied(quest, progress) ? GuideDone : GuideOpen;
        return int.Parse($"{state}{GuideKind(group):00}00{group}", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// On entering the world: a 0.70 character without any profession-line task gets its first one (740 "The Birth of New
    /// Hero": "You need to choose your profession first", Ctrl+S; NewTask.idres [1-740]). The original server offered it
    /// in the Quest Guide (ShowNewTask 1), which the 0.70 client opened at once on the first login. OpenVCO keeps the guide
    /// closed (owner choice, client 8a64881) and starts the task instead, so it shows and is tracked in the Voyage Log from the
    /// first login; the guide lists it as an accepted row [server choice]. The profession is optional (owner, 2026-12-19): the
    /// task is started once per character, can be abandoned in the Voyage Log and is not started again; nothing opens the
    /// profession window.
    /// </summary>
    public void OfferGuideTask()
    {
        if (!IsV070) return;
        IReadOnlyList<int> line = ClientText.GuideTasks(GuideProfessionGroup);
        if (line.Count == 0 || line.Any(id => QuestActive(id) || QuestCompleted(id))) return;
        if (!IsBot && Character.ProfessionLineStarted) return;
        QuestDefinition? first = line.Select(QuestBook.Find).FirstOrDefault(quest => quest != null && QuestAvailable(quest));
        if (first == null) return;
        if (IsBot)
        {
            // playerbots keep the plain offer: their quest behaviour would chase an accepted 740 to Verne without a profession
            _guideOffer = first.Id;
            SendScript($"ShowNewTask 1 {first.Id} {GuideProfessionGroup}", "(quest guide offer)");
            return;
        }
        _guideOffer = 0;
        Character.ProfessionLineStarted = true;
        StartQuest(first);
        if (first.Id == ProfessionQuestId && Character.WorkRoute == 0)
            SystemMessage(ProfessionOptionalPrompt, SystemMessageKind.Prompt);
    }

    /// <summary>
    /// "NewTaskOk &lt;mode&gt; &lt;group&gt;" [RE]: mode 1 accepts the offered task; mode 0 (a row of the list) tracks the group's open
    /// task in the logbook (SeeRw_ListNum = -id, as the logbook's own watch). The number may also be a task id (accepted either way).
    /// </summary>
    public void GuideOk(int mode, int number)
    {
        if (mode == 1)
        {
            int offer = _guideOffer;
            QuestDefinition? quest = offer != 0 && (number == offer || number == GuideGroupOf(offer)) ? QuestBook.Find(offer) : null;
            quest ??= QuestBook.Find(number) is { } named && GuideGroupOf(named.Id) > 0 && QuestAvailable(named) ? named : null;
            if (quest == null || !QuestAvailable(quest))
            {
                SystemMessage("That task is not available.");
                return;
            }
            _guideOffer = 0;
            StartQuest(quest);
            Log.Info(Tag, $"{Name} accepts guide task {quest.Id}");
            return;
        }
        QuestProgress? open = Character.Quests.FirstOrDefault(progress => progress.Id == number)
            ?? Character.Quests.FirstOrDefault(progress => GuideGroupOf(progress.Id) == number);
        if (open != null) WatchTask("SeeRw_ListNum", -open.Id);
    }
}
