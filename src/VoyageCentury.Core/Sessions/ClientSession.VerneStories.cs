using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Verne's story tasks come into the Voyage Log by themselves when they open (owner, 2026-12-29): one quiet chat line, no window. He
/// has two lines of them: the profession line (740-766) and the stories by level (806 ... 880). Of each only
/// the next one, never a second beside one that is open, so an old captain with many of them open gets no flood. A task dropped from the
/// log is not added again; Verne still offers it.
/// </summary>
public sealed partial class ClientSession
{
    private const int VerneId = 28047;

    /// <summary>[our choice, 2026-12-29] With this many tasks open none is added: the rest of the log is for what the captain takes himself.</summary>
    public const int StoriesUpToTasks = 15;

    /// <summary>The 740 line has its own first step (OfferGuideTask); below this level nothing stands beside it.</summary>
    private const int StoriesBesideFirstTask = 10;

    private int _storiesSeenAt = -1;

    /// <summary>Which of Verne's lines a task belongs to; 0 = it is no story of his that is told once.</summary>
    private int VerneLine(QuestDefinition quest)
    {
        if (quest.Giver != VerneId || quest.Repeatable || quest.CooldownHours > 0 || quest.Event.Length > 0 || quest.Company.Length > 0 || quest.OfferTalk.Count > 0
            || quest.After != 0 || GuideGroupOf(quest.Id) == 0) return 0;
        // the beginner's guide (614-617) teaches the first steps and is no story
        return quest.Id is >= 614 and <= 617 ? 0 : quest.Id is >= 740 and <= 766 ? 1 : 2;
    }

    /// <summary>Called when a level may have been reached (stats refreshed): looks only after a change.</summary>
    private void StoriesAfterLevel()
    {
        int seen = ProfessionLevel * 10_000 + TotalSkillLevel;
        if (!_inventorySent || seen == _storiesSeenAt) return;
        AddVerneStories();
    }

    public void AddVerneStories()
    {
        if (!IsV070 || IsBot || !InWorld || _offerNext != 0) return;
        _storiesSeenAt = ProfessionLevel * 10_000 + TotalSkillLevel;
        if (QuestActive(ProfessionQuestId) && ProfessionLevel < StoriesBesideFirstTask) return;
        var busy = Character.Quests.Select(p => QuestBook.Find(p.Id)).OfType<QuestDefinition>().Select(VerneLine).ToHashSet();
        var added = new List<QuestDefinition>();
        foreach (var line in QuestBook.ByGiver[VerneId].Select(quest => (Quest: quest, Line: VerneLine(quest))).Where(q => q.Line > 0 && !busy.Contains(q.Line)).GroupBy(q => q.Line).OrderBy(g => g.Key))
        {
            if (Character.Quests.Count >= StoriesUpToTasks) break;
            // the profession is optional, and its first task is started once (ProfessionLineStarted)
            QuestDefinition? next = line.Select(q => q.Quest).Where(q => q.Id != ProfessionQuestId && !Character.DroppedStories.Contains(q.Id) && CanAbandon(q) && !QuestCompleted(q.Id) && QuestAvailable(q))
                .OrderBy(q => q.MinLevel).ThenBy(q => q.Id).FirstOrDefault();
            if (next == null) continue;
            StartQuest(next, quiet: true);
            added.Add(next);
        }
        if (added.Count > 0)
            SystemMessage(Tr("New from Verne in your Voyage Log: {0}.").Replace("{0}", OwnList(added.Select(quest => Tr(QuestTitle(quest))))));
    }
}
