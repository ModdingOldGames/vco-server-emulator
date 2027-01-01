using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// The Labourers' Guild ("Master of Alliance", 8xxyy) tasks, rebuilt from research-070/labour_quests_070.csv
/// (docs/research/bbo-wiki-crossref-quests.md, Labour section). Each row is one step of a task.ini task: the first step keeps
/// the task id (8xxyy), later steps use the journal key (8xxyyss) as their id. Articles and counts follow the 0.70 journal
/// text (task.ini 8xxyyss) [client]; rewards the 2008-09 English IGG / sfvc tables and the 2009 Japanese wiki; titles task.ini
/// (first step) or IGG/BBO (later steps). The skill whose EXP is paid is the one that produces the article. The skill gate is
/// the larger of the source's gate and the level that makes the article (recipe level, gathering level 1 + 10(L-1), crop
/// level). Rows marked "estimate" take the median of the sourced rows of the same 20-level gate band [estimate].
/// Replaces the title-heuristic Labour tasks of Generator.Quests (LabourTask).
/// </summary>
public sealed partial class Generator
{
    private const string LabourFile = "labour_quests_070.csv";

    /// <summary>Gate band of a Labour row: 1-20, 21-40, 41-60, 61-80, 81+.</summary>
    internal static int LabourBand(int gate) => Math.Clamp((Math.Max(1, gate) - 1) / 20, 0, 4);

    private void RebuildLabourQuests070()
    {
        string path = Path.Combine(_gameFolder, "research-070", LabourFile);
        List<ItemCsv.Row> rows = ItemCsv.Read(path);
        if (rows.Count == 0) { _notes.Add($"labour quests: {LabourFile} missing, title heuristic kept"); return; }
        var old = _quests.Where(q => q.Category == "Labour").ToList();
        var giverOfCity = new Dictionary<int, int>();
        foreach (QuestOut q in old) giverOfCity.TryAdd(TaskCity(q.Id), q.Giver);
        _quests.RemoveAll(q => q.Category == "Labour" || IsLabourId(q.Id));
        var npcs = AllNpcs();

        int Production(string key)
        {
            int best = int.MaxValue;
            foreach (RecipeOut r in _recipes.Where(r => r.Name == key)) best = Math.Min(best, r.SkillLevel);
            foreach ((string k, int level) in _ores.Concat(_logs).Concat(_crops)) if (k == key) best = Math.Min(best, 1 + 10 * (level - 1));
            return best == int.MaxValue ? 1 : best;
        }
        List<QuestItemOut> Items(string text) => text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => s.Split('*')).Select(p => new QuestItemOut { Name = p[0].Trim(), Amount = p.Length > 1 && int.TryParse(p[1], out int n) ? n : 1 }).ToList();

        // Band medians of the sourced rows (gold, EXP, reputation over the rows that pay them).
        var sourced = rows.Where(r => r["estimate"].Length == 0).ToList();
        int Median(IEnumerable<int> values) { var v = values.Where(x => x > 0).OrderBy(x => x).ToList(); return v.Count == 0 ? 0 : v[v.Count / 2]; }
        int BandMedian(int band, string column) => Median(sourced.Where(r => LabourBand(r.Int("gate") ?? 1) == band).Select(r => r.Int(column) ?? 0));

        int built = 0, estimated = 0, unknownItems = 0, noGiver = 0;
        foreach (ItemCsv.Row row in rows)
        {
            int id = row.Int("id") ?? 0;
            int city = TaskCity(id);
            int giver = giverOfCity.GetValueOrDefault(city);
            if (giver == 0)
            {
                giver = npcs.Where(n => n.Name == "Master of Alliance" && n.Scene / 1000 == 1000 + city).OrderBy(n => n.Id).Select(n => n.Id).FirstOrDefault();
                giverOfCity[city] = giver;
            }
            if (giver == 0) { noGiver++; continue; }
            var requires = Items(row["items"]);
            unknownItems += requires.Count(i => _client.Name(i.Name) == null);
            string skill = row["skill"];
            int gate = row.Int("gate") ?? 0;
            int make = requires.Count == 0 ? 1 : requires.Max(i => Production(i.Name));
            string[] est = row["estimate"].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            int band = LabourBand(Math.Max(gate, make));
            int Field(string column) => est.Contains(column) ? BandMedian(band, column) : row.Int(column) ?? 0;
            var quest = new QuestOut
            {
                Id = id,
                Name = row["title"],
                Kind = row["kind"].Length > 0 ? row["kind"] : "Bring",
                Category = "Labour",
                Giver = giver,
                Gold = Field("gold"),
                Experience = Field("exp"),
                Skill = skill.Length > 0 ? skill : null,
                Reputation = Field("rep"),
                Amity = row.Int("amity") ?? 0,
                OfferKey = $"task:{row["step"]}",
                Done = "Good, honest work.",
            };
            if (quest.Kind == "Bring")
            {
                quest.Target = giver;
                quest.Item = requires[0].Name;
                quest.TargetName = requires[0].Name;
                quest.Count = requires.Count == 1 ? requires[0].Amount : requires.Count;   // with Requires: one per article carried (ClientSession.Carried)
                if (requires.Count > 1) quest.Requires = requires;
                quest.Offer = "Bring me " + string.Join(", ", requires.Select(i => $"{i.Amount} {NameOf(i.Name)}")) + ".";
            }
            else if (quest.Kind == "Kill")
            {
                quest.TargetName = row["target"];
                quest.Count = row.Int("count") ?? 1;
                quest.Offer = $"Defeat {quest.Count} {quest.TargetName}.";
            }
            else
            {
                quest.Target = giver;
                quest.Offer = "Come back to me when the guild's requests are done.";
            }
            int minSkill = Math.Max(gate, make);
            string[] others = row["any_skill"].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (others.Length > 0)
            {
                // any one of the crafts will do (the 2008 guide on 85802: "Sewing or Forging or Ship Building skill above level 89")
                quest.MinAnySkill = new SortedDictionary<string, int>(others.Append(skill).ToDictionary(s => s, _ => minSkill), StringComparer.Ordinal);
                quest.Tip = $"Level {minSkill} in one of these crafts is enough: {string.Join(", ", quest.MinAnySkill.Keys.Select(NameOf))}.";
            }
            else if (skill.Length > 0 && minSkill > 0) quest.MinSkills = new SortedDictionary<string, int> { [skill] = Math.Max(1, minSkill) };
            else if (gate > 0) quest.MinLevel = gate; // "any skill N" (IGG): the profession level, the highest skill
            if (row["give"].Length > 0) quest.GiveItems = Items(row["give"]);
            if (row["rewards"].Length > 0) quest.RewardItems = Items(row["rewards"]);
            // the men's and the women's cut of one article: each captain gets his own (QuestRewards)
            if (quest.RewardItems is [var mens, var womens] && Regex.Replace(NameOf(mens.Name), @"\bMale\b", "Female") is var cut && cut != NameOf(mens.Name) && cut == NameOf(womens.Name))
                quest.RewardChoice = true;
            foreach (QuestItemOut item in (quest.RewardItems ?? new()).Concat(quest.GiveItems ?? new()).Concat(requires)) EnsureLabourArticle(item.Name);
            if (row["reward_title"].Length > 0) quest.RewardTitle = row["reward_title"];
            var pre = row["prereq"].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToList();
            if (pre.Count > 0) quest.Prerequisites = pre;
            if (est.Length > 0) estimated++;
            quest.Source = $"{LabourFile} (task.ini {row["step"]}, {row["city"]}; title: {row["title_source"]}): {row["source"]}"
                + (row["note"].Length > 0 ? $"; {row["note"]}" : "")
                + (est.Length > 0 ? $"; {string.Join("/", est)} [estimate: median of the sourced Labour rows of the gate band {band * 20 + 1}-{band * 20 + 20}]" : "")
                + (make > gate && gate > 0 ? $"; skill gate raised from {gate} to {make}, the level that makes the article [server]" : "");
            _quests.Add(quest);
            built++;
        }
        // Links that point at a step not built (no giver) are dropped.
        var ids = _quests.Select(q => q.Id).ToHashSet();
        foreach (QuestOut q in _quests.Where(q => q.Category == "Labour" && q.Prerequisites != null)) q.Prerequisites!.RemoveAll(p => !ids.Contains(p));
        _notes.Add($"labour quests: {built} built from {LabourFile} ({old.Count} title-heuristic tasks replaced), {estimated} with estimated fields, {noGiver} without a giver, {unknownItems} unknown article key(s)");
    }

    /// <summary>City number of a task id: 8xxyy -> xx, 8xxyyss -> xx.</summary>
    private static int TaskCity(int id) => id >= 1_000_000 ? id / 10000 % 100 : id / 100 % 100;

    private static bool IsLabourId(int id) => id is >= 80100 and < 90000 && id % 100 is > 0 and < 20 || id is >= 8_010_000 and < 9_000_000;

    private readonly HashSet<string> _labourGeneric = new(StringComparer.Ordinal);

    /// <summary>
    /// Generic Labour task articles (EnsureLabourArticle) whose other-sex twin is made later (crafted products): "High-Level
    /// Female Warrior Armor" takes the picture and price of "High-Level Male Warrior Armor" [estimate], so no article keeps the
    /// 190101 cannonball placeholder (Content070Tests). Runs after the crafting passes, then sweeps the remaining placeholders.
    /// </summary>
    private void FillLabourTwinArticles()
    {
        int filled = 0;
        foreach (string key in _labourGeneric)
        {
            if (!_goods.TryGetValue(key, out GoodsOut? goods) || goods.Photo != 190101 || _client.Name(key) is not { } name) continue;
            string twinName = name.Contains("Female", StringComparison.Ordinal) ? name.Replace("Female", "Male", StringComparison.Ordinal)
                : System.Text.RegularExpressions.Regex.Replace(name, @"\bMale\b", "Female");
            if (twinName == name || KeyOf(twinName) is not { } twin || twin == key || !_goods.TryGetValue(twin, out GoodsOut? other) || other.Photo == 190101) continue;
            goods.Photo = other.Photo;
            goods.Price = other.Price;
            _goodsSources[key] = $"Labour quest article '{name}' (namelist) [high: name]; photo and price of '{twinName}' ({twin}) [estimate]";
            filled++;
        }
        if (filled > 0) _notes.Add($"labour articles: {filled} take the picture and price of their other-sex twin");
        // articles made by the passes after ApplyItemResearch070 (discovery logbooks, trophies of later monsters ...) get the
        // icon of their type as well, so no article keeps the 190101 cannonball placeholder
        int late = SweepPlaceholderPhotos();
        if (late > 0) _notes.Add($"placeholder photos: {late} late articles take the icon of their type");
    }

    /// <summary>Quest articles the item data lacks (passports, drawings, the Exquisite Gift): generic task articles [low].</summary>
    private void EnsureLabourArticle(string key)
    {
        if (KnownItem(key) || _client.Name(key) is not { } name) return;
        bool drawing = DrawingWords.IsMatch(name);
        if (!drawing) _labourGeneric.Add(key);
        EnsureItem(key, drawing ? 140802 : 190101, drawing ? 1000 : 1, drawing ? "Drawing" : "Task", drawing ? 11 : 13, 1,
            $"Labour quest article '{name}' (namelist) [high: name]; generic {(drawing ? "drawing" : "task")} photo and price [low]");
    }

    /// <summary>
    /// Products of makingitem.ini the Labour tasks ask for that EnsureProduct cannot place (their namelist name has no known
    /// base article): the Fire figureheads (generic figurehead data; ItemResearch070 fills stats from the ship-equipment
    /// tables), and articles whose base is named differently (the closest article of the same family: props and photo copied,
    /// price x1.3 [low]).
    /// </summary>
    private bool EnsureLabourProduct(string key, string name, string skill)
    {
        if (skill == "SKILL_SHIPBUILDING" && Regex.IsMatch(name, @"^Fire \w+(?: \w+)? Figurehead$"))
        {
            string? like = new[] { "IDName00003994", "IDName00004002" }.FirstOrDefault(KnownItem);
            EnsureItem(key, like != null ? PhotoOfItem(like) : 190621, 1000, "Figurehead", 13, 1, $"makingitem.ini shipbuilding product '{name}'; figurehead photo [low], price [low]");
            return true;
        }
        if (!LabourProductBases.TryGetValue(key, out string? baseKey) || !KnownItem(baseKey)) return false;
        if (!HandHasGoods(key) && !_goods.ContainsKey(key))
        {
            _goods[key] = new GoodsOut { Photo = PhotoOfItem(baseKey), Price = Math.Max(1, (int)(PriceOfItem(baseKey) * 1.3)) };
            _goodsSources[key] = $"'{name}': same family as {NameOf(baseKey)} ({baseKey}): photo and props copied, price x1.3 [low]";
        }
        if (!HandHasProps(key) && !_itemProps.ContainsKey(key))
        {
            if (_handProps.TryGetProperty(baseKey, out System.Text.Json.JsonElement props))
                _itemProps[key] = props.EnumerateObject().ToDictionary(p => p.Name, p => (object)p.Value.Clone());
            else if (_itemProps.TryGetValue(baseKey, out Dictionary<string, object>? made))
                _itemProps[key] = new Dictionary<string, object>(made);
            DropShopWeaponMark(key);
        }
        return true;
    }

    /// <summary>Labour-task products and the article whose data they copy (namelist names differ from their family's).</summary>
    private static readonly Dictionary<string, string> LabourProductBases = new(StringComparer.Ordinal)
    {
        ["IDName00000655"] = "IDName00000651", // High-Level Male Battle Uniform <- European Male Battle Uniform
        ["IDName00000656"] = "IDName00000652", // High-Level Female Battle Uniform
        ["IDName00000667"] = "IDName00000663", // High-Level Male Warrior Uniform <- European Male Warrior Uniform
        ["IDName00000668"] = "IDName00000664", // High-Level Female Warrior Uniform
        ["IDName00000741"] = "IDName00000737", // High-Level Male Warrior Lord Armor <- Male Lord Armor
        ["IDName00000447"] = "IDName00000446", // Light Broadaxe <- High-Level Broadax (namelist spells the family two ways)
        ["IDName00003547"] = "IDName00003543", // High-Level Shock Fire Gun <- High-Level Flintlock (the gun one tier below)
        ["IDName00003548"] = "IDName00003544", // Accurate Shock Fire Gun <- Accurate Flintlock
        ["IDName00003549"] = "IDName00003545", // Rapid-fire Shock Fire Gun <- Rapid-fire Flintlock
        ["IDName00003657"] = "IDName00003655", // "Secondary Antidote recipe" (the namelist's name of the potion) <- Low-level Antidote
    };
}
