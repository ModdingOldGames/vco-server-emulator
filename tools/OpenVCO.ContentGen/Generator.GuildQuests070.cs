namespace OpenVCO.ContentGen;

/// <summary>
/// The Merchant Guild's city tasks (7xxyy), after every pass that sets their goods and pay:
/// data/game/research-070/guild-quests-070.csv. Column purchasing: the Purchasing level the guild master asks for (IGG's forum
/// guide of 2007-02-21, igg-forum/quests_found.csv; the fandom list ours came from stops at Istanbul). An empty cell changes nothing.
/// Columns silver and experience: pay that differs from what the earlier passes set, with its source.
/// Column bridge: a task the server does not offer (data/game/quest-hidden.csv); what followed it follows the task before it.
/// </summary>
public sealed partial class Generator
{
    /// <summary>
    /// Trade goods the 2007-2009 city lists put on a port's shelf and the FAQ's list, which the stock comes from, leaves out or
    /// names in a way that matches no article: data/game/research-070/goods-on-sale-070.csv. The price is the good's own
    /// (Generator.Items: from its level when no list quotes one).
    /// </summary>
    private void AddGoodsOnSale070()
    {
        foreach (ItemCsv.Row row in GoodsOnSale070())
        {
            string? place = FindPlace(row["city"]);
            if (place == null || !_traderGoods.TryGetValue(place, out var stock) || stock.Keys.Contains(row["item"])) continue;
            _traderGoods[place] = (stock.Keys.Append(row["item"]).ToList(), stock.Source + $"; {row["name"]}: {row["source"]} (goods-on-sale-070.csv)");
        }
    }

    private List<ItemCsv.Row> GoodsOnSale070() => Is070 ? ItemCsv.Read(Path.Combine(_gameFolder, "research-070", "goods-on-sale-070.csv")) : [];

    private void ApplyGuildQuests070()
    {
        List<ItemCsv.Row> rows = ItemCsv.Read(Path.Combine(_gameFolder, "research-070", "guild-quests-070.csv"));
        int gates = 0;
        foreach (ItemCsv.Row row in rows)
        {
            if (_quests.FirstOrDefault(q => q.Id == row.Int("id")) is not { Category: "Merchant" } quest) continue;
            if (row.Int("purchasing") is int level and > 0)
            {
                (quest.MinSkills ??= [])["US_TRADE"] = level;
                quest.Source += $"; Purchasing {level}: guild-quests-070.csv [{row["source"]}]";
                gates++;
            }
            if (row.Int("silver") is int silver)
            {
                quest.Source += $"; silver {quest.Gold} -> {silver}: guild-quests-070.csv [{row["pay_source"]}]";
                quest.Gold = silver;
            }
            if (row.Int("experience") is int experience)
            {
                quest.Source += $"; EXP {quest.Experience} -> {experience}: guild-quests-070.csv [{row["pay_source"]}]";
                quest.Experience = experience;
            }
        }
        int bridged = 0;
        foreach (ItemCsv.Row row in rows.Where(r => r["bridge"] == "1"))
        {
            int hidden = row.Int("id") ?? 0;
            List<int> before = _quests.FirstOrDefault(q => q.Id == hidden)?.Prerequisites ?? [];
            foreach (QuestOut next in _quests.Where(q => q.Prerequisites?.Contains(hidden) == true))
            {
                next.Prerequisites = next.Prerequisites!.Where(id => id != hidden).Concat(before).Distinct().ToList();
                if (next.Prerequisites.Count == 0) next.Prerequisites = null;
                next.Source += $"; follows {(before.Count > 0 ? string.Join(", ", before) : "nothing")}: {hidden} is not offered (guild-quests-070.csv)";
                bridged++;
            }
        }
        _notes.Add($"merchant guild tasks: {gates} Purchasing levels from IGG's guide; {bridged} tasks follow the one before a task that is not offered");
    }
}
