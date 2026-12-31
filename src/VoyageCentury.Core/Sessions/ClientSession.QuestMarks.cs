using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Quest marks (OpenVCO feature, Find NPC "!" / "?"): the server tells the client which NPCs have a task for this player,
/// by the same rule the dialogue offers tasks with, so a marked NPC always has the task in his dialogue. Sent as the
/// Quest_Offers table (ProgressTables.QuestOffers) whenever it changes: a task accepted, handed in or abandoned, a level
/// or skill gained, a scene entered (event windows and repeat timers).
/// </summary>
public sealed partial class ClientSession
{
    public const int QuestMarkAvailable = 1;
    public const int QuestMarkReady = 2;

    private string _questMarksSent = "";
    private string _questMarksLevels = "";

    /// <summary>The tasks this NPC offers this player now (ShowQuests' list, in its order).</summary>
    public IEnumerable<QuestDefinition> OffersOf(int npc)
        => OfferedBy(npc).OrderByDescending(quest => quest.MinLevel).ThenBy(QuestBook.IndexOf);

    /// <summary>
    /// The marks: (NPC, task, state, title) for every task an NPC offers now (QuestAvailable) and every accepted task
    /// ready to hand in (the hand-in of OnNpcTalked: its ReturnTo and QuestSatisfied).
    /// </summary>
    public List<(int Npc, int Quest, int State, string Name)> QuestMarks()
    {
        var marks = new List<(int, int, int, string)>();
        foreach (QuestDefinition quest in QuestBook.Quests)
        {
            // a giver the player can talk to (Talk: present, not hidden by an event)
            if (quest.Giver == 0 || !Context.Data.Npcs.TryGetValue(quest.Giver, out NpcDefinition? giver) || !Events.Visible(giver) || !QuestAvailable(quest)) continue;
            marks.Add((quest.Giver, quest.Id, QuestMarkAvailable, QuestTitle(quest)));
        }
        foreach (QuestProgress progress in Character.Quests)
        {
            if (QuestBook.TaskOf(progress) is not { } quest || quest.ReturnTo == 0 || !QuestSatisfied(quest, progress)) continue;
            marks.Add((quest.ReturnTo, quest.Id, QuestMarkReady, QuestTitle(quest)));
        }
        return marks;
    }

    /// <summary>Sends the marks when they differ from what the client has.</summary>
    public void SendQuestMarks()
    {
        if (!InWorld) return;
        List<(int Npc, int Quest, int State, string Name)> marks = QuestMarks();
        string signature = string.Join(";", marks.Select(mark => $"{mark.Npc}:{mark.Quest}:{mark.State}"));
        if (signature == _questMarksSent) return;
        _questMarksSent = signature;
        SendTable(ProgressTables.QuestOffers, marks.Select(mark => new object[] { mark.Npc, mark.Quest, mark.State, DialogueText(mark.Name), QuestAnswer(mark.Quest) }));
    }

    /// <summary>The number of a task's answer in the dialogue of its giver.</summary>
    private int QuestAnswer(int quest) => QuestBook.Find(quest) is { } task ? FirstQuestOption + QuestBook.IndexOf(task) : 0;

    /// <summary>After a stat refresh: the marks again only when a level that gates tasks moved (QuestAvailable's minimums).</summary>
    private void RefreshQuestMarks()
    {
        string levels = $"{ProfessionLevel}|{ActiveShip.LevelMove}|{string.Join(",", Character.Skills.Select(skill => skill.Level))}|"
            + string.Join(",", Character.UniqueSkills.Select(skill => skill.Key + skill.Level));
        if (levels == _questMarksLevels) return;
        _questMarksLevels = levels;
        SendQuestMarks();
    }

    /// <summary>An NPC whose menu has no "Quests" option still offers his tasks (Talk adds the option).</summary>
    private bool NeedsQuestsOption(NpcDefinition npc)
        => npc.Options.All(option => option.Action != OpenVCO.Protocol.DialogueAction.Quests)
           && npc.Extra.All(option => option.Option != QuestsOption)
           && (OfferedBy(npc.Id).Any() || LockedAt(npc.Id).Any());
}
