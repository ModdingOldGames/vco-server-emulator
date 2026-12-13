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

    /// <summary>The State column of a Task_Accepted row: the guide code on 0.70 for tasks the guide knows, else 1.</summary>
    public int TaskAcceptedState(QuestProgress progress)
    {
        int group = IsV070 ? ClientText.GuideGroup(progress.Id) : 0;
        if (group <= 0) return 1;
        QuestDefinition? quest = QuestBook.Find(progress.Id);
        int state = quest != null && QuestSatisfied(quest, progress) ? GuideDone : GuideOpen;
        return int.Parse($"{state}{GuideKind(group):00}00{group}", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>On entering the world: a 0.70 character without any profession-line task is offered its first one.</summary>
    public void OfferGuideTask()
    {
        if (!IsV070) return;
        IReadOnlyList<int> line = ClientText.GuideTasks(GuideProfessionGroup);
        if (line.Count == 0 || line.Any(id => QuestActive(id) || QuestCompleted(id))) return;
        QuestDefinition? first = line.Select(QuestBook.Find).FirstOrDefault(quest => quest != null && QuestAvailable(quest));
        if (first == null) return;
        _guideOffer = first.Id;
        SendScript($"ShowNewTask 1 {first.Id} {GuideProfessionGroup}", "(quest guide offer)");
        SendScript("NewTaskFlash 1", "(quest guide flash)");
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
            QuestDefinition? quest = offer != 0 && (number == offer || number == ClientText.GuideGroup(offer)) ? QuestBook.Find(offer) : null;
            quest ??= QuestBook.Find(number) is { } named && ClientText.GuideGroup(named.Id) > 0 && QuestAvailable(named) ? named : null;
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
            ?? Character.Quests.FirstOrDefault(progress => ClientText.GuideGroup(progress.Id) == number);
        if (open != null) WatchTask("SeeRw_ListNum", -open.Id);
    }
}
