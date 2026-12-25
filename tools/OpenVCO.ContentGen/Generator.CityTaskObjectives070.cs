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
/// "SILVER*n" among the items is silver to pay (Fee); alone it makes the task a purchase from the guild (73003, whose text the
/// client lacks: IGG's and 17173's task tables). "EXACTSILVER*n": the silver to have in the purse, judged and not taken (74403,
/// whose three tests the server asks at once; the riddles' answers are those of the IGG guide). Kind Earn: silver to gain since the task was taken (72203). Column step: the journal step that names the goods, when it is not the first
/// (74303: the list of goods comes in the second).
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
            if (row["kind"] == "Earn")
            {
                quest.Kind = "Earn";
                quest.Gain = true;
                quest.Target = 0;
                quest.Item = null;
                quest.TargetName = null;
                quest.Targets = null;
                quest.Requires = null;
                quest.Count = Parse(row["items"])[0].Amount;
                quest.Offer = $"Earn {quest.Count} silver coins more than you have now, then come back to me.";
            }
            else if (row["kind"] == "Kill")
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
                quest.Fee = items.FirstOrDefault(i => i.Name == "SILVER")?.Amount;
                quest.ExactSilver = items.FirstOrDefault(i => i.Name == "EXACTSILVER")?.Amount;
                items.RemoveAll(i => i.Name is "SILVER" or "EXACTSILVER");
                if (items.Count == 0)
                {
                    quest.Kind = "Talk";
                    quest.Target = quest.Giver;
                    quest.Item = null;
                    quest.TargetName = null;
                    quest.Targets = null;
                    quest.Requires = null;
                    quest.Count = 1;
                    quest.Offer = row["client_text"];
                    quest.OfferKey = null;
                    quest.Source += $"; objective: buy from the guild for {quest.Fee} silver (city_task_objectives_070.csv; IGG and 17173 task tables) (was {before}, title rule)";
                    applied++;
                    continue;
                }
                quest.Kind = "Bring";
                quest.Target = quest.Giver;
                quest.Targets = null;
                quest.Item = items[0].Name;
                quest.TargetName = items[0].Name;
                quest.Count = items.Count == 1 ? items[0].Amount : items.Count;   // with Requires: one per article carried (ClientSession.Carried)
                quest.Requires = items.Count > 1 ? items : null;
                // the ten beads of 75803: named by the client, in no catalogue
                foreach (string key in items.Select(i => i.Name).Where(k => !KnownItem(k)))
                    EnsureItem(key, 190101, 1000, "Task", 13, 1, $"0.70 namelist {key} '{NameOf(key)}' (quest article) [high: name]; photo, price [low]");
                quest.Offer = "Bring me " + string.Join(", ", items.Select(i => $"{i.Amount} {NameOf(i.Name)}")) + ".";
            }
            string step = row["step"].Length > 0 ? row["step"] : "01";
            quest.OfferKey = $"task:{id}{step}";
            quest.Source = quest.Source.Replace("objective kept from the title rule", "objective from the journal (city_task_objectives_070.csv)")
                + $"; objective: task.ini {id}{step} '{row["client_text"]}' [client] (was {before}, title rule)";
            applied++;
        }
        _notes.Add($"city task objectives: {applied} Ares/Merchant tasks take their objective from the 0.70 journal ({rows.Count} rows)");
    }
}
