namespace OpenVCO.ContentGen;

/// <summary>
/// Objectives of the Ares Warrior Alliance and Merchant Guild city tasks (6xxyy / 7xxyy) whose objective the title rule of
/// Generator.Quests guessed (Source "objective kept from the title rule"): data/game/research-070/city_task_objectives_070.csv,
/// read off the task's own 0.70 journal step (task.ini 6xxyy01 / 7xxyy01) [client]. Ares: the ships to sink ("sink 5 North Sea
/// Golden Eye Armed Ships"; the journal's misspelt region prefixes read as the sea regions: Gribratal = Gibraltar, Ryuku Islands
/// = Ryukyu, Nanyang = South Sea, Corsica "Iron Fist" = the Iron Hand rank) or the monsters to kill ("Kill Queen Bee, Killer Bees and Poison Stingers five for each").
/// Merchant: every good and count the order names, the goods sold on the way left out ("sell 20 baskets of Wheat ... then buy
/// 12 baskets of Olives" asks for the Olives). Only steps whose every number the parse accounted for are in the table; the
/// rewards stay as the research passes set them. docs/research/bbo-wiki-crossref-quests.md section 9.
/// </summary>
public sealed partial class Generator
{
    private void ApplyCityTaskObjectives070()
    {
        string path = Path.Combine(_gameFolder, "research-070", "city_task_objectives_070.csv");
        List<ItemCsv.Row> rows = ItemCsv.Read(path);
        int applied = 0;
        foreach (ItemCsv.Row row in rows)
        {
            int id = row.Int("id") ?? 0;
            QuestOut? quest = _quests.FirstOrDefault(q => q.Id == id);
            if (quest == null) continue;
            List<QuestItemOut> Parse(string text) => text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => s.Split('*')).Select(p => new QuestItemOut { Name = p[0].Trim(), Amount = p.Length > 1 && int.TryParse(p[1], out int n) ? n : 1 }).ToList();
            string before = $"{quest.Kind} {quest.TargetName ?? quest.Item} x{quest.Count}";
            quest.Scene = null;
            quest.GiveItems = null;
            quest.Drops = null;
            quest.TravelTo = null;
            if (row["kind"] == "Kill")
            {
                List<QuestItemOut> targets = Parse(row["targets"]);
                quest.Kind = "Kill";
                quest.Target = 0;
                quest.Item = null;
                quest.Requires = null;
                quest.TargetName = targets[0].Name;
                quest.Count = targets.Sum(t => t.Amount);
                quest.Targets = targets.Count > 1 ? targets : null;
                if (targets.Count == 1) quest.Count = targets[0].Amount;
                quest.Offer = string.Join(", ", targets.Select(t => $"{t.Amount} {t.Name}")) + ": defeat them, then come back to me.";
            }
            else
            {
                List<QuestItemOut> items = Parse(row["items"]);
                quest.Kind = "Bring";
                quest.Target = quest.Giver;
                quest.Targets = null;
                quest.Item = items[0].Name;
                quest.TargetName = items[0].Name;
                quest.Count = items.Count == 1 ? items[0].Amount : items.Count;   // with Requires: one per article carried (ClientSession.Carried)
                quest.Requires = items.Count > 1 ? items : null;
                quest.Offer = "Bring me " + string.Join(", ", items.Select(i => $"{i.Amount} {NameOf(i.Name)}")) + ".";
            }
            quest.OfferKey = $"task:{id}01";
            quest.Source = quest.Source.Replace("objective kept from the title rule", "objective from the journal (city_task_objectives_070.csv)")
                + $"; objective: task.ini {id}01 '{row["client_text"]}' [client] (was {before}, title rule)";
            applied++;
        }
        _notes.Add($"city task objectives: {applied} Ares/Merchant tasks take their objective from the 0.70 journal ({rows.Count} rows)");
    }
}
