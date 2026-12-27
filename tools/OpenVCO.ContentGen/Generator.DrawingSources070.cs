using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>A drawing drop of sea targets (generated recipes.json "DrawingDrops"): one drawing of the list, at ChancePercent a sinking.</summary>
public sealed class DrawingDropOut
{
    /// <summary>"rank:N" (pirate ships of the pirate ladder's rank N, not traffic) or "ship:&lt;name&gt;" (a named boss or flagship).</summary>
    public string Target { get; set; } = "";
    public List<string> Drawings { get; set; } = new();
    public int ChancePercent { get; set; }
    public string Source { get; set; } = "";
}

/// <summary>
/// Where drawings come from besides the shops (docs/research/bbo-wiki-crossref-crafting.md; vc.woniu.com cjwt: "plain drawings
/// are sold by NPCs, high ones come from quests and pirates" [medium]), from data/game/research-070/items/drawing_sources_070.csv:
/// - quest rewards: a 0.70 quest whose reward text names a drawing ("上尉指挥剑设计图1张", 17173 alliance tables 2005-07; 0.70
///   task.ini) gets the drawing as a real reward item. Only [medium]/[high] rows of a drawing a recipe needs; Labour quests are left to
///   their own rebuild (Generator.LabourQuests070); a "random weapon drawing" reward stays text (no fixed article).
/// - pirate drops: the captains of the pirate ladder (vc.woniu.com captain pages (c)2008: each rank drops its rank's drawings), the
///   named sea bosses (52pk 2007-06-28 boss table, IGG forum tid 6824 2007-01-05), the battlefield flagships and the navy and royal
///   fleet leaders. No source gives a rate: one drawing of the list at 2 % a captain and 10 % a boss or flagship [estimate, slow side].
/// Land monsters list no drawing a recipe needs; trade and armed merchant captains already drop their rank's command-weapon drawing
/// (SeaWorld.CaptainDrawing, seacombat.json Traffic.DrawingPercent).
/// </summary>
public sealed partial class Generator
{
    private readonly List<DrawingDropOut> _drawingDrops = new();

    /// <summary>Drawing -> where it comes from besides the shops ("quest 63304", "sea rank 3", "sea Barbarossa II").</summary>
    private readonly SortedDictionary<string, List<string>> _drawingSources = new(StringComparer.Ordinal);

    public const int CaptainDrawingPercent = 2, BossDrawingPercent = 10;

    /// <summary>The pirate ladder (seacombat.json Ranks) by captain grade: woniu grades 1-10 are ranks 1-10, 16-18 (Scorpion, Fear,
    /// Nightmare, Caribbean) ranks 11-13.</summary>
    private static readonly Dictionary<string, int> CaptainGrades = new(StringComparer.Ordinal)
    {
        ["瘸腿船长"] = 1, ["铁手船长"] = 2, ["钢牙船长"] = 3, ["金眼船长"] = 4, ["豺狼船长"] = 5, ["猎鹰船长"] = 6, ["飞虎船长"] = 7,
        ["骷髅船长"] = 8, ["魔鬼船长"] = 9, ["死神船长"] = 10, ["毒蝎船长"] = 16, ["恐惧船长"] = 17, ["梦魇船长"] = 18,
    };

    /// <summary>Source names of sea bosses -> our world spawn names (seacombat.json WorldSpawns), by the English or Chinese name.</summary>
    private static readonly (string Pattern, string Ship)[] SeaBosses =
    {
        ("Barbarossa", "Barbarossa II"), ("Emman?uel Wynne", "Emanuel Wynne"), ("Esteba|Catalina|Caterina", "Tom Estanbar Katharina"),
        ("Dampier", "William Dampier"), ("Ali Raja", "Ali Rajah"), ("St[öo]rtebeker|Startebeker", "Klaus Stortebeker"),
        ("Francis Drake", "Francis Drake"), ("Thomas Tew", "Thomas Tew"), ("Murayama", "Murayama Toan"), ("Hilton", "Hilton Laces"),
        ("Edward Teach", "Edward Teach (Blackbeard)"), ("Wang Zhi|^Oji", "Wang Zhi"), ("Amakusa", "Tokisada Amakusa Shiro"),
        ("William Kidd", "William Kidd"), ("查理威尔上将", "General Charlie Will"), ("克鲁兹上将", "General Cruz"),
        ("约翰·霍金斯|John Hawkins", "John Hawkins"), ("塞亨马缪尔·罗伯茨|Bartholomew Roberts", "Bartholomew Roberts"),
        ("瑞典皇家舰队首领", "Gothenburg"), ("莫卧尔皇家舰队首领", "Ganj-i-Sawai"),
        ("^Crete Battlefield", "Crete Pirate Flagship"), ("^Corsica Battlefield", "Corsica Pirate Flagship"),
        ("^Gibraltar Battlefield", "Gibraltar Pirate Flagship"), ("^North Sea Battlefield", "The North Sea Pirate Flagship"),
        ("^Baltic Battlefield", "Baltic Sea Pirate Flagship"), ("^Black Sea Battlefield", "The Black Sea Pirate Flagship"),
        ("^Cape of Good Hope Battlefield", "Cape of Good Hope Pirate Flagship"), ("^Gulf of Aden Battlefield", "The Gulf of Aden Pirate Flagship"),
        ("^South Sea Battlefield", "The South Sea Pirate Flagship"), ("^Ryukyu Battlefield", "The Ryukyu Islands Pirate Flagship"),
    };

    private static string? SeaTargetOf(string name)
    {
        if (name.Length == 0) return null;
        foreach ((string pattern, string ship) in SeaBosses)
            if (Regex.IsMatch(name, pattern)) return "ship:" + ship;
        Match grade = Regex.Match(name, @"\b(?:pirate|smuggler|armed) ship captain, grade (\d+)");
        int g = grade.Success ? int.Parse(grade.Groups[1].Value) : CaptainGrades.GetValueOrDefault(name.Trim());
        if (g == 0) foreach ((string cn, int n) in CaptainGrades) if (name.Contains(cn, StringComparison.Ordinal)) { g = n; break; }
        if (g is >= 1 and <= 10) return "rank:" + g;
        if (g is >= 16 and <= 18) return "rank:" + (g - 5);
        return null;
    }

    private void ApplyDrawingSources070()
    {
        string path = Path.Combine(_gameFolder, "research-070", "items", "drawing_sources_070.csv");
        if (!File.Exists(path)) return;
        var rows = ItemCsv.Read(path);
        var byId = _quests.ToDictionary(q => q.Id);
        int rewarded = 0, skippedLow = 0;
        var drops = new SortedDictionary<string, (SortedSet<string> Drawings, SortedSet<string> Evidence)>(StringComparer.Ordinal);
        foreach (ItemCsv.Row row in rows)
        {
            string drawing = row["drawing_key"];
            if (!_drawingBases.ContainsKey(drawing)) continue; // only drawings some recipe needs are articles
            string confidence = row["confidence"].ToLowerInvariant();
            if (confidence.Contains("bbo") || row["evidence"].Contains("BBO-Wiki", StringComparison.Ordinal) && !row["evidence"].Contains("research-070", StringComparison.Ordinal)) continue;
            string type = row["source_type"];
            if (type == "quest")
            {
                if (!int.TryParse(row["quest_id_or_monster"], out int id) || !byId.TryGetValue(id, out QuestOut? quest)) continue;
                // Low ids are the running numbers of a page (IGG's quest list), not 0.70 quest ids: they hit other quests ("Wolf Fang
                // Jewelry" 138, our "Costume Day"). A row of that list, and any row of the drawings connected on 2026-12-26, wants
                // the quest's name too. The rows of 21 rewards that went to a wrong quest carry the right 0.70 id now.
                if (id < 10000 && (DrawingsByChineseName.ContainsValue(drawing) || row["evidence"].StartsWith("data/game/research-070/igg-site/quests_found.csv", StringComparison.Ordinal))
                    && !quest.Name.Equals(row["quest_or_monster_name"], StringComparison.OrdinalIgnoreCase)) continue;
                // an expedition split into journal steps (Generator.AresJournal070) pays on its last step
                if (_rewardStep070.TryGetValue(id, out int last) && byId.TryGetValue(last, out QuestOut? end)) quest = end;
                if (confidence is not ("medium" or "high" or "medium-high")) { skippedLow++; continue; }
                if (quest.Category.Contains("Labour", StringComparison.OrdinalIgnoreCase)) continue;
                quest.RewardItems ??= new List<QuestItemOut>();
                if (quest.RewardItems.Any(item => item.Name == drawing)) { AddDrawingSource(drawing, $"quest {id}"); continue; }
                // a choice set stays a choice of articles; the drawing comes on top of it (the set gets its Choice marks first:
                // unmarked, every reward would be an option, the drawing too)
                if (quest.RewardChoice == true && !quest.RewardItems.Any(item => item.Choice == true))
                    foreach (QuestItemOut item in quest.RewardItems) item.Choice = true;
                quest.RewardItems.Add(new QuestItemOut { Name = drawing, Amount = 1 });
                quest.Source += $" || reward drawing {drawing} ({NameOf(drawing)}): drawing_sources_070.csv ({row["evidence"].Split(';')[0].Trim()}) [{confidence}]";
                AddDrawingSource(drawing, $"quest {id}");
                rewarded++;
            }
            else if (type is "pirate_drop" or "monster_drop")
            {
                string? target = SeaTargetOf(row["quest_or_monster_name"]) ?? SeaTargetOf(row["quest_id_or_monster"]);
                if (target == null) continue;
                if (!drops.TryGetValue(target, out var entry)) drops[target] = entry = (new SortedSet<string>(StringComparer.Ordinal), new SortedSet<string>(StringComparer.Ordinal));
                entry.Drawings.Add(drawing);
                entry.Evidence.Add(row["evidence"].Split(';')[0].Trim());
            }
        }
        foreach ((string target, var entry) in drops)
        {
            int chance = target.StartsWith("rank:", StringComparison.Ordinal) ? CaptainDrawingPercent : BossDrawingPercent;
            _drawingDrops.Add(new DrawingDropOut
            {
                Target = target,
                Drawings = entry.Drawings.ToList(),
                ChancePercent = chance,
                Source = $"drawing_sources_070.csv: {string.Join("; ", entry.Evidence.Take(3))}{(entry.Evidence.Count > 3 ? $" (+{entry.Evidence.Count - 3})" : "")}; one drawing of the list at {chance} % a sinking [estimate]",
            });
            foreach (string drawing in entry.Drawings) AddDrawingSource(drawing, "sea " + target);
        }
        _notes.Add($"drawing sources: {rewarded} quest reward(s) added ({skippedLow} low-confidence row(s) left as text), {_drawingDrops.Count} sea drop target(s) for {_drawingDrops.SelectMany(d => d.Drawings).Distinct().Count()} drawing(s)");
    }

    private void AddDrawingSource(string drawing, string source)
    {
        if (!_drawingSources.TryGetValue(drawing, out List<string>? list)) _drawingSources[drawing] = list = new List<string>();
        if (!list.Contains(source)) list.Add(source);
    }
}
