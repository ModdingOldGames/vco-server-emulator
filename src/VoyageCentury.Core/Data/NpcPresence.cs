using System.Text.RegularExpressions;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>
/// Which NPCs stand in the world (docs/npc-presence.md). Every NPC stays in the data; the server only keeps some out of the
/// world (EventDirectory.Visible: not spawned, not in Find NPC, no quest marks, cannot be talked to):
/// <list type="bullet">
/// <item>NpcDefinition.Hidden from the hand-made data/game/npc-hidden.csv (id,name,reason): NPCs with no quest, shop or
/// service in our 0.70 game (the Jute and Linen "NPCs" of the suburbs, which 0.70 has as wild plants). Applied before the
/// quest check, so a quest that names one of them is not offered (QuestCompletability).</item>
/// <item>After the quest check, an NPC that only gives or takes quests (no shop, no service option) is hidden when none of
/// those quests can be completed, and stands in the world only while an event window of its quests is open when all of them
/// are event quests ("MM-DD..MM-DD": the Love Envoy's Valentine tasks, the Dumpling King's Dragon Boat Festival).</item>
/// </list>
/// </summary>
public static class NpcPresence
{
    public const string HiddenListFile = "npc-hidden.csv";

    private static readonly Regex Window = new(@"^\d\d-\d\d\.\.\d\d-\d\d$", RegexOptions.CultureInvariant);

    /// <summary>The hidden list (id -> reason); a missing file hides nothing.</summary>
    public static Dictionary<int, string> ReadHiddenList(EmulatorSettings settings)
    {
        var list = new Dictionary<int, string>();
        string path = settings.Resolve(Path.Combine("data", "game", HiddenListFile));
        if (!File.Exists(path)) return list;
        foreach (string line in File.ReadLines(path).Skip(1))
        {
            string[] cells = line.Split(',', 3);
            if (cells.Length < 3 || !int.TryParse(cells[0], out int id)) continue;
            list[id] = cells[2].Trim().Trim('"');
        }
        return list;
    }

    /// <summary>Marks the NPCs of data/game/npc-hidden.csv; returns how many it found.</summary>
    public static int ApplyHiddenList(EmulatorSettings settings, Dictionary<int, NpcDefinition> npcs)
    {
        int count = 0;
        foreach ((int id, string reason) in ReadHiddenList(settings))
        {
            if (!npcs.TryGetValue(id, out NpcDefinition? npc)) continue;
            npc.Hidden = reason.Length > 0 ? reason : "listed in npc-hidden.csv";
            count++;
        }
        return count;
    }

    /// <summary>A quest giver and nothing else: no shop, no service option, not an event or court NPC.</summary>
    public static bool QuestOnly(NpcDefinition npc, GameData data)
        => npc.Event.Length == 0 && !Sessions.ClientSession.IsIdentifier(npc) && npc.Name != "Hell Messenger" && (npc.Shop == null || npc.Shop.Count == 0) && npc.Extra.Count == 0 && !data.Courts.ContainsKey(npc.Id)
            && npc.Options.Count > 0 && npc.Options.All(option => option.Action is DialogueAction.Quests or DialogueAction.Bye);

    /// <summary>
    /// After the quest check: quest-only NPCs whose quests are all hidden are hidden; those whose offered quests are all event
    /// quests get their windows. Returns (hidden, windowed).
    /// </summary>
    public static (int Hidden, int Windowed) ApplyQuestPurpose(GameData data, QuestBook book)
    {
        var refs = new Dictionary<int, List<QuestDefinition>>();
        void Add(int npc, QuestDefinition quest)
        {
            if (npc == 0) return;
            if (!refs.TryGetValue(npc, out List<QuestDefinition>? list)) refs[npc] = list = [];
            if (!list.Contains(quest)) list.Add(quest);
        }
        foreach (QuestDefinition quest in book.Quests)
        {
            Add(quest.Giver, quest);
            Add(quest.ReturnNpc, quest);
            if (quest.Kind is QuestKind.Talk or QuestKind.Deliver || quest.Kind == QuestKind.Bring && quest.Target != 0) Add(quest.Target != 0 ? quest.Target : quest.Giver, quest);
        }
        int hidden = 0, windowed = 0;
        foreach (NpcDefinition npc in data.Npcs.Values)
        {
            if (npc.Hidden.Length > 0 || !QuestOnly(npc, data) || !refs.TryGetValue(npc.Id, out List<QuestDefinition>? quests)) continue;
            List<QuestDefinition> offered = quests.Where(q => !book.IsHidden(q.Id)).ToList();
            if (offered.Count == 0)
            {
                npc.Hidden = $"none of its quests can be completed in this world ({string.Join(", ", quests.Select(q => q.Id).Take(6))}{(quests.Count > 6 ? ", ..." : "")})";
                hidden++;
                continue;
            }
            if (offered.All(q => Window.IsMatch(q.Event)))
            {
                npc.QuestWindows = offered.Select(q => q.Event).Distinct(StringComparer.Ordinal).OrderBy(w => w, StringComparer.Ordinal).ToList();
                windowed++;
            }
        }
        Log.Info("Content", $"NPC presence: {data.Npcs.Values.Count(n => n.Hidden.Length > 0)} NPC(s) kept out of the world ({hidden} without a completable quest), {windowed} stand there only during their quests' event windows");
        return (hidden, windowed);
    }
}
