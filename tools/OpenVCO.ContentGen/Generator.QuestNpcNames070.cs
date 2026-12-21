using System.Text.Json;
using OpenVCO.Formats.Misc;

namespace OpenVCO.ContentGen;

/// <summary>
/// Quest NPCs whose 0.70 name is a description ("Drowning Young Man", "Laborious miner") get a personal name in
/// data/game/npc-names.csv, and the server's NpcNames.Personalize puts it in for the exact 0.70 name. Where the quest prose
/// speaks of them in other words ("a young man from drowning", "the diligent miner"), data/game/research-070/quest-npc-names-070.json
/// rewrites that phrase with the name from the table, so the text and the name over the NPC agree.
/// </summary>
public sealed partial class Generator
{
    private sealed class QuestNpcNames070
    {
        public List<QuestNpcNameEdit070> Edits { get; set; } = new();
    }

    private sealed class QuestNpcNameEdit070
    {
        public int Quest { get; set; }
        public int Npc { get; set; }
        public string Field { get; set; } = "";
        public string From { get; set; } = "";
        public string To { get; set; } = "";
    }

    private void ApplyQuestNpcNames070()
    {
        string path = Path.Combine(_gameFolder, "research-070", "quest-npc-names-070.json");
        if (!File.Exists(path)) return;
        var table = JsonSerializer.Deserialize<QuestNpcNames070>(File.ReadAllText(path)) ?? new QuestNpcNames070();
        var names = NpcNameTable.Read(Path.Combine(_gameFolder, NpcNameTable.FileName)).GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First());
        var byId = _quests.GroupBy(q => q.Id).ToDictionary(g => g.Key, g => g.First());
        int done = 0;
        var missed = new List<string>();
        foreach (QuestNpcNameEdit070 e in table.Edits)
        {
            if (!byId.TryGetValue(e.Quest, out QuestOut? q) || !names.TryGetValue(e.Npc.ToString(), out NpcNameRow? row) || row.Name.Length == 0)
            { missed.Add($"{e.Quest}: no quest or no name for NPC {e.Npc}"); continue; }
            string text = e.Field switch { "Offer" => q.Offer, "Done" => q.Done, "Journal" => q.Journal ?? "", _ => "" };
            if (!text.Contains(e.From, StringComparison.Ordinal)) { missed.Add($"{e.Quest} {e.Field}: '{e.From}' not in the text"); continue; }
            string to = e.To.Replace("{name}", row.Name.Trim()).Replace("{called}", NpcNameTable.Called(row.Name, row.Title, row.Original));
            text = text.Replace(e.From, to, StringComparison.Ordinal);
            if (e.Field == "Offer") q.Offer = text; else if (e.Field == "Done") q.Done = text; else q.Journal = text;
            q.Source += $"; {e.Field.ToLowerInvariant()}: NPC {e.Npc} named as in npc-names.csv (quest-npc-names-070.json)";
            done++;
        }
        _notes.Add($"quest NPC names in prose: {done} phrases named" + (missed.Count > 0 ? "; missed: " + string.Join("; ", missed) : ""));
    }
}
