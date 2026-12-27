namespace OpenVCO.ContentGen;

/// <summary>
/// The owner's rule for repeatable and ship tasks (2026-12-23, docs/design/quest-gaps.md "Ship task pay"), after every pass
/// that writes quest rewards:
/// <list type="bullet">
/// <item>the daily tasks of data/game/quest-items-once.csv hand out their gear the first time a character finishes them
/// only (ItemsOnce; a row taken out switches a task back); later hand-ins pay the same silver and EXP;</item>
/// <item>a sea task never lifts a player more than one level at its gate (data/game/quest-reward-caps.csv: 401 and 804;
/// otherwise the 0.70 pay, 2-63 times the sinkings like every 0.70 sea task, stays);</item>
/// <item>the novice pirate tasks say that guns, not hooks, win at that level (Tip).</item>
/// </list>
/// </summary>
public sealed partial class Generator
{
    private const string GunsTip = "At your level the guns win where the hooks lose; for the Iron Fists, buy a Light Armed Ship at the Athens shipyard.";

    // 746 "Collect Special Plants": where its plants are and that the trader's Linen is another article (ClientSession.QuestPlants)
    private const string PlantsTip = "Both plants grow wild in the Athens Suburb. Click one to pick it: you need no skill and no hoe. The Linen a Trader sells is cloth, not the plant.";

    // 745 "Warm Cloth": which animals carry the wool and where the nearest are (a player's report, 2026-12-25; owner's yes)
    private const string WoolTip = "Goats and Bellwethers carry both kinds of wool, Fine Wool less often. The nearest graze in the Athens Suburb.";

    // 83603 "Uneasy People" and 84802 "Royal Escort" only say "Bring me ...": the armour is a tailor's work (owner's yes 2026-12-25)
    private const string ExplorationArmorTip = "A tailor can sew this armor from Sewing level 31.";
    private const string RoyalKnightArmorTip = "A tailor can sew this armor from Sewing level 61, after learning the Royal Knight Armor Drawing. An alchemist can earn it from the Master of Alliance in Malacca.";

    // 617 "Practice Sea Battle" and 62406 "Sea Battle Training": the starter ship cannot win against Peg Leg Armed Ships (SEA-07,
    // docs/sea-combat.md 6c). Our own advice [server]; the 0.70 text only says to buy ammunition. No numbers: they may be rebalanced.
    private const string FirstSeaFightTip = "The ship you start with is no match for these. Have the Shipyard Boss in Athens Port rebuild her into a Light Armed Ship, mount guns on both sides, hire a full crew and load plenty of cannonballs. Then click the blue anchor of the Crete Battlefield on the world map to sail in. Only ships you sink count.";

    private void ApplyRepeatableTaskPay070()
    {
        int once = 0, capped = 0;
        string onceList = Path.Combine(_gameFolder, "quest-items-once.csv");
        if (File.Exists(onceList))
            foreach (string line in File.ReadLines(onceList).Skip(1))
            {
                if (!int.TryParse(line.Split(',')[0], out int id) || _quests.FirstOrDefault(q => q.Id == id) is not { } quest) continue;
                quest.ItemsOnce = true;
                quest.Source += "; gear the first time only, later hand-ins pay silver and EXP [owner 2026-12-23, quest-items-once.csv]";
                once++;
            }
        string caps = Path.Combine(_gameFolder, "quest-reward-caps.csv");
        if (File.Exists(caps))
            foreach (string line in File.ReadLines(caps).Skip(1))
            {
                string[] cell = line.Split(',', 4);
                if (cell.Length < 4 || !int.TryParse(cell[0], out int id) || !int.TryParse(cell[2], out int experience)) continue;
                if (_quests.FirstOrDefault(q => q.Id == id) is not { } quest || quest.Experience <= experience) continue;
                quest.Source += $"; EXP {quest.Experience:N0} -> {experience:N0}: {cell[3].Trim('"')} [owner rule 2026-12-23]";
                quest.Experience = experience;
                capped++;
            }
        foreach (QuestOut quest in _quests.Where(q => q.Id is 757 or 766)) quest.Tip = GunsTip;
        foreach (QuestOut quest in _quests.Where(q => q.Id == 746)) quest.Tip = PlantsTip;
        foreach (QuestOut quest in _quests.Where(q => q.Id == 745)) quest.Tip = WoolTip;
        foreach (QuestOut quest in _quests.Where(q => q.Id == 83603)) quest.Tip = ExplorationArmorTip;
        foreach (QuestOut quest in _quests.Where(q => q.Id == 84802)) quest.Tip = RoyalKnightArmorTip;
        foreach (QuestOut quest in _quests.Where(q => q.Id is 617 or 62406)) quest.Tip = FirstSeaFightTip;
        _notes.Add($"repeatable task pay: {once} tasks give their gear the first time only, {capped} sea tasks capped at one level");
    }
}
