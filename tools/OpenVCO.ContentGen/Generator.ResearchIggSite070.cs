using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// The official IGG English site's game guide (vc.igg.com/getting/*, read through web.archive.org, data/game/research-070/igg-site,
/// pages_read.csv: 200 pages, snapshot nearest 2009-01-05, 2008-2009 preferred). Official publisher text is the top web tier:
/// it wins over the fan sources (17173 order matches, wikis, forum posts) and loses only to the 0.70 client's own data.
/// Rows of 2010+ snapshots are a later era (AGENTS.md): listed and compared, never applied. Runs after every research pass,
/// before the BBO pass and the refit. Applied: alliance-quest rewards (Ares/Merchant/Labourer/Adventurer/story tables, matched
/// by English name + giver city + alliance) where ours are guessed or fan-sourced; ship-equipment / item prices still
/// [estimate]. Compared only: recipes (client makingitem.ini), ship classes (ships.json, hand-made), colony levels
/// (colonies.json, hand-made), the 2009 route skills (client tooltips), trader stock (2007 and 2009 city lists).
/// Listed: rules, sea bosses, siege prizes, colony offers. Counts: summary.json "0.70 research igg-site ...";
/// details: research070.json IggSite. docs/content-sources.md.
/// </summary>
public sealed partial class Generator
{
    private readonly SortedDictionary<string, int> _iggApplied = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _iggConfirmed = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _iggNotes = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _iggConflicts = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _iggTables = new(StringComparer.Ordinal);
    private readonly List<object> _iggRules = new();

    private static readonly string[] IggDomains = { "quests", "recipes", "ship equipment", "items", "ships", "colonies", "route skills", "traders", "rules" };

    private void IggApplied(string domain) => _iggApplied[domain] = _iggApplied.GetValueOrDefault(domain) + 1;
    private void IggConfirmed(string domain) => _iggConfirmed[domain] = _iggConfirmed.GetValueOrDefault(domain) + 1;

    private void IggNote(string domain, string text)
    {
        if (!_iggNotes.TryGetValue(domain, out List<string>? list)) _iggNotes[domain] = list = new List<string>();
        list.Add(text);
    }

    private void IggConflict(string domain, string text)
    {
        if (!_iggConflicts.TryGetValue(domain, out List<string>? list)) _iggConflicts[domain] = list = new List<string>();
        list.Add(text);
    }

    private object IggSiteReport() => new
    {
        Tables = _iggTables,
        Applied = _iggApplied,
        Confirmed = _iggConfirmed,
        Conflicts = _iggConflicts,
        Notes = _iggNotes,
        Rules = _iggRules,
    };

    /// <summary>An igg-site CSV as research rows (table name: file stem + "_igg").</summary>
    private List<ResearchRow> IggTable(string folder, string file)
    {
        string path = Path.Combine(folder, file);
        var rows = new List<ResearchRow>();
        if (!File.Exists(path)) return rows;
        List<List<string>> cells = ResearchWorld070Tables.ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿'));
        if (cells.Count == 0) return rows;
        List<string> header = cells[0].Select(h => h.Trim()).ToList();
        string table = Path.GetFileNameWithoutExtension(file) + "_igg";
        for (int i = 1; i < cells.Count; i++)
        {
            if (cells[i].Count < 2) continue;
            var row = new SortedDictionary<string, string>(StringComparer.Ordinal);
            for (int c = 0; c < header.Count; c++) row[header[c]] = c < cells[i].Count ? cells[i][c].Trim() : "";
            rows.Add(new ResearchRow(table, rows.Count, JsonSerializer.SerializeToElement(row)));
        }
        _iggTables[table] = rows.Count;
        return rows;
    }

    /// <summary>Snapshots of 2010 or later are a later era (AGENTS.md): compared or listed, never applied.</summary>
    private static bool IggTrusted(ResearchRow row) => row.Text("era") == "0.70 era";

    private static int? IggInt(string text)
    {
        string digits = Regex.Replace(text, @"[\s,]", "");
        return int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : null;
    }

    private void ApplyResearchIggSite070()
    {
        string folder = Path.Combine(_gameFolder, "research-070", "igg-site");
        if (!Directory.Exists(folder)) { _notes.Add("0.70 research igg-site (research-070/igg-site/*.csv) missing: not applied"); return; }
        IggQuests(IggTable(folder, "quests_found.csv"));
        IggRecipes(IggTable(folder, "recipes_found.csv"));
        IggShipEquipment(IggTable(folder, "ship_equipment_found.csv"), "ship equipment");
        IggShipEquipment(IggTable(folder, "cannons_2008_found.csv"), "ship equipment");
        IggShipEquipment(IggTable(folder, "items_found.csv"), "items");
        IggShips(IggTable(folder, "ships_found.csv"));
        IggColonies(IggTable(folder, "colony_levels_found.csv"));
        IggRouteSkills(IggTable(folder, "route_skills_found.csv"));
        IggTraders(IggTable(folder, "city_info_found.csv"), "goods", "2009 city list");
        IggTraders(IggTable(folder, "city_npcs_2007_found.csv"), "trader_goods", "2007 city sheet");
        IggRules(IggTable(folder, "rules_found.csv"));
        foreach (string listed in new[] { "sea_bosses_found.csv", "siege_prizes_found.csv", "siege_domains_found.csv", "colony_offers_found.csv",
                     "colony_indices_found.csv", "material_recipes_found.csv", "ship_rebuild_found.csv", "pages_read.csv" })
            IggTable(folder, listed);
        foreach (string domain in IggDomains)
            _notes.Add($"0.70 research igg-site {domain}: {_iggApplied.GetValueOrDefault(domain)} applied, {_iggConfirmed.GetValueOrDefault(domain)} confirmed, "
                + $"{_iggConflicts.GetValueOrDefault(domain)?.Count ?? 0} conflict(s), {_iggNotes.GetValueOrDefault(domain)?.Count ?? 0} note(s)");
    }

    // ----------------------------------------------------------------- quests

    private static readonly Dictionary<string, string> IggQuestCategory = new(StringComparer.Ordinal)
    {
        ["Ares"] = "Ares", ["Merchant"] = "Merchant", ["Labourer"] = "Labour", ["Adventurer"] = "Adventurer", ["Story"] = "Story",
    };

    private static string IggShow(QuestOut q) =>
        $"silver {q.Gold} EXP {q.Experience} {q.Skill}{(q.SkillRewards is { Count: > 0 } extra ? " + " + string.Join(" + ", extra.Select(x => $"{x.Key} {x.Value}")) : "")} reputation {q.Reputation} amity {q.Amity}";

    /// <summary>The city of the quest's giver: the giver's scene, else the city prefix of the client's task title ("Beirut#...").</summary>
    private string IggGiverPlace(QuestOut quest)
    {
        string place = _npcs.FirstOrDefault(n => n.Id == quest.Giver) is { } giver ? PlaceOfScene(giver.Scene) : "";
        if (place.Length > 0) return place;
        foreach (JsonElement hand in _handNpcs.EnumerateArray())
            if (hand.GetProperty("Id").GetInt32() == quest.Giver && hand.TryGetProperty("Scene", out JsonElement scene) && PlaceOfScene(scene.GetInt32()) is { Length: > 0 } handPlace)
                return handPlace;
        Match title = Regex.Match(quest.Source, @"task.ini d+ '([^'#]+)#");
        return title.Success ? FindPlace(title.Groups[1].Value) ?? title.Groups[1].Value : "";
    }

    private string? IggPlace(string city) => city.Length == 0 ? null : EnPlace(city switch { "Venicia" => "Venice", "Bei Jing" => "Beijing", "Hambur" => "Hamburg", "阿尔及尔" => "Algiers", "Sussex" => "Suez", "Seramang" => "Semarang", "Quan zhou" => "Quanzhou", "Soul" => "Seoul", "Zhi Gu" => "Zhigu", _ => city }) ?? city;

    /// <summary>quests_found_igg: the five alliance / story task tables (ac=35-39, Feb 2009). A row matches a quest of the same
    /// alliance with the same English name whose giver stands in the row's city. Rewards still guessed or fan-sourced ([medium]:
    /// 17173 order matches, wikis) take the official values (silver, reputation, amity, character-skill EXP; ship EXP such as
    /// maneuver / armour is not modelled and is noted); rewards from the 0.70 client ([high]) are only compared. Choice rewards,
    /// item rewards and rows with several matches are notes.</summary>
    private void IggQuests(List<ResearchRow> rows)
    {
        var byQuest = new Dictionary<int, List<ResearchRow>>();
        foreach (ResearchRow row in rows)
        {
            if (!IggQuestCategory.TryGetValue(row.Text("sheet"), out string? category)) continue;
            string name = Norm(row.Text("quest_name"));
            string? place = IggPlace(row.Text("giver_city"));
            var named = _quests.Where(q => q.Category == category && Norm(q.Name) == name).ToList();
            var matches = place == null ? new List<QuestOut>() : named.Where(q => Norm(IggGiverPlace(q)) == Norm(place)).ToList();
            if (matches.Count == 0)
            {
                if (named.Count > 0)
                    IggNote("quests", $"{row.Text("sheet")} '{row.Text("quest_name")}' ({row.Text("giver_city")}): {named.Count} quest(s) of that name, none given in that city ({string.Join(", ", named.Select(q => $"{q.Id} {IggGiverPlace(q)}"))}): not applied");
                continue;
            }
            foreach (QuestOut q in matches)
            {
                if (!byQuest.TryGetValue(q.Id, out List<ResearchRow>? list)) byQuest[q.Id] = list = new List<ResearchRow>();
                list.Add(row);
            }
        }
        foreach ((int id, List<ResearchRow> list) in byQuest.OrderBy(x => x.Key))
        {
            QuestOut quest = _quests.First(q => q.Id == id);
            var distinct = list.GroupBy(r => r.Text("rewards_text")).Select(g => g.First()).ToList();
            if (distinct.Count > 1)
            {
                IggNote("quests", $"{id} '{quest.Name}': {distinct.Count} IGG rows of that name and city with different rewards ({string.Join(" / ", distinct.Select(r => r.Text("rewards_text")))}): not applied");
                continue;
            }
            IggQuestReward(quest, distinct[0]);
        }
    }

    private void IggQuestReward(QuestOut quest, ResearchRow row)
    {
        string rewards = row.Text("rewards_text");
        if (row.Text("notes").Contains("reward is a formula", StringComparison.Ordinal)) { IggNote("quests", $"{quest.Id} '{quest.Name}': IGG reward is a formula ('{rewards}', {Cite(row)}): kept {IggShow(quest)}"); return; }
        if (row.Text("choice") == "yes") { IggNote("quests", $"{quest.Id} '{quest.Name}': IGG choice reward '{rewards}' ({Cite(row)}): not modelled, kept {IggShow(quest)}"); return; }
        int? silver = IggInt(row.Text("silver")), rep = IggInt(row.Text("reputation")), amity = IggInt(row.Text("amity"));
        var skills = new List<(string Skill, int Value)>();
        foreach (string part in row.Text("skill_exp").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] kv = part.Split('=');
            if (kv.Length == 2 && IggInt(kv[1]) is int v) skills.Add((kv[0].Trim(), v));
        }
        string shipExp = row.Text("ship_exp");
        bool unnamedExp = row.Text("notes").Contains("skill not named", StringComparison.Ordinal);
        if (silver == null && rep == null && amity == null && skills.Count == 0) { IggNote("quests", $"{quest.Id} '{quest.Name}': IGG rewards '{rewards}' have no silver/EXP/reputation ({Cite(row)})"); return; }
        string? tag = ExistingRewardTag(quest.Source);
        string was = IggShow(quest);
        if (tag == "high" || !IggTrusted(row))
        {
            var diffs = new List<string>();
            if (silver is int s && s != quest.Gold) diffs.Add($"silver {s} vs {quest.Gold}");
            if (rep is int r && r != quest.Reputation) diffs.Add($"reputation {r} vs {quest.Reputation}");
            if (amity is int a && a != quest.Amity) diffs.Add($"amity {a} vs {quest.Amity}");
            foreach ((string skill, int v) in skills)
            {
                int ours = skill == quest.Skill ? quest.Experience : quest.SkillRewards?.GetValueOrDefault(skill) ?? 0;
                if (ours != v) diffs.Add($"{skill} {v} vs {ours}");
            }
            if (diffs.Count == 0) IggConfirmed("quests");
            else IggConflict("quests", $"{quest.Id} '{quest.Name}': IGG {string.Join("; ", diffs)} ({Cite(row)}): kept the [{tag}] values");
            return;
        }
        var changes = new List<string>();
        if (silver is < 0) { IggNote("quests", $"{quest.Id} '{quest.Name}': IGG silver {silver} (the player pays) is not modelled as a reward: silver 0"); silver = 0; }
        if (rep is < 0) { IggNote("quests", $"{quest.Id} '{quest.Name}': IGG reputation {rep} (a loss) is not modelled: kept {quest.Reputation}"); rep = quest.Reputation; }
        int newGold = silver ?? 0, newRep = rep ?? 0;
        if (newGold != quest.Gold) { changes.Add($"silver {quest.Gold}->{newGold}"); quest.Gold = newGold; }
        if (newRep != quest.Reputation) { changes.Add($"reputation {quest.Reputation}->{newRep}"); quest.Reputation = newRep; }
        if (amity is int am && am != quest.Amity) { changes.Add($"amity {quest.Amity}->{am}"); quest.Amity = am; }
        if (skills.Count > 0)
        {
            (string first, int firstValue) = skills[0];
            if (first != quest.Skill || firstValue != quest.Experience) { changes.Add($"EXP {quest.Experience} {quest.Skill}->{firstValue} {first}"); quest.Experience = firstValue; quest.Skill = first; }
            var extra = new SortedDictionary<string, int>(skills.Skip(1).Where(x => x.Skill != first).ToDictionary(x => x.Skill, x => x.Value), StringComparer.Ordinal);
            bool same = (quest.SkillRewards?.Count ?? 0) == extra.Count && extra.All(x => quest.SkillRewards!.TryGetValue(x.Key, out int v) && v == x.Value);
            if (!same) { changes.Add(extra.Count == 0 ? "extra skill EXP removed" : string.Join(", ", extra.Select(x => $"{x.Key} +{x.Value}"))); quest.SkillRewards = extra.Count == 0 ? null : extra; }
        }
        else if (quest.Experience != 0)
            IggNote("quests", $"{quest.Id} '{quest.Name}': IGG names no character-skill EXP ('{rewards}'): kept EXP {quest.Experience} {quest.Skill}");
        if (shipExp.Length > 0) IggNote("quests", $"{quest.Id} '{quest.Name}': IGG ship EXP '{shipExp}' is not modelled");
        if (unnamedExp) IggNote("quests", $"{quest.Id} '{quest.Name}': IGG EXP without a skill name ('{rewards}'): EXP kept");
        if (changes.Count == 0) { IggConfirmed("quests"); return; }
        if (tag != null) IggConflict("quests", $"{quest.Id} '{quest.Name}': [{tag}] {was} replaced by the official IGG table ({Cite(row)})");
        quest.Source += $" || rewards (official IGG guide {row.Text("sheet")} #{row.Text("no")} '{row.Text("quest_name")}' {row.Text("giver_city")}, was {was}): {Cite(row)}";
        IggApplied("quests");
    }

    // ----------------------------------------------------------------- recipes

    /// <summary>recipes_found_igg (production guide ac=5/73/206): compared with the client's makingitem.ini recipes (skill level,
    /// material counts). The client wins; differences are conflicts, unknown products notes.</summary>
    private void IggRecipes(List<ResearchRow> rows)
    {
        int unknown = 0;
        foreach (ResearchRow row in rows.Where(IggTrusted))
        {
            string product = Regex.Replace(row.Text("product"), @"\s*\(.*\)$", "").Trim();
            string? key = V4ItemKey(product);
            RecipeOut? recipe = key == null ? null : _recipes.FirstOrDefault(r => r.Name == key);
            if (recipe == null) { unknown++; continue; }
            var diffs = new List<string>();
            if (IggInt(row.Text("skill_level")) is int level && level != recipe.SkillLevel) diffs.Add($"skill level {level} vs {recipe.SkillLevel}");
            foreach (string part in row.Text("materials").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                Match m = Regex.Match(part, @"^(\d+)\s*x\s*(.+)$");
                if (!m.Success) continue;
                string? mat = V4ItemKey(m.Groups[2].Value.Trim());
                if (mat == null) continue;
                IngredientOut? ing = recipe.Ingredients.FirstOrDefault(i => i.Name == mat);
                int amount = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                if (ing == null) diffs.Add($"{m.Groups[2].Value.Trim()} not an ingredient");
                else if (ing.Amount != amount) diffs.Add($"{NameOf(mat)} x{amount} vs x{ing.Amount}");
            }
            if (diffs.Count == 0) IggConfirmed("recipes");
            else IggConflict("recipes", $"{product}: IGG {string.Join("; ", diffs)} ({Cite(row)}): kept the client recipe");
        }
        if (unknown > 0) IggNote("recipes", $"{unknown} 2008-2009 IGG recipe rows name a product the server has no recipe for (name not matched)");
    }

    // ----------------------------------------------------------------- ship equipment and items

    /// <summary>ship_equipment_found_igg (ac=60, Apr 2009), cannons_2008_found_igg (cannontypes.php, May 2008) and items_found_igg
    /// (ac=6): prices compared with the server's goods. A 2008-2009 price replaces a price still tagged [estimate]; any other
    /// difference is a conflict (kept).</summary>
    private void IggShipEquipment(List<ResearchRow> rows, string domain)
    {
        int unknown = 0;
        foreach (ResearchRow row in rows)
        {
            if (IggInt(row.Text("price")) is not int price || price <= 0) continue;
            string name = row.Text("name");
            string? key = V4ItemKey(name);
            if (key == null || !_goods.TryGetValue(key, out GoodsOut? goods)) { unknown++; continue; }
            if (goods.Price == price) { IggConfirmed(domain); continue; }
            string source = _goodsSources.GetValueOrDefault(key) ?? "";
            bool estimated = Regex.IsMatch(source, @"price \d+[^;|]*\[estimate\]") || source.Length == 0;
            if (estimated && IggTrusted(row))
            {
                _goodsSources[key] = (source.Length > 0 ? source + " | " : "") + $"price {goods.Price}->{price}: official IGG guide {Cite(row)}";
                IggNote(domain, $"{name}: price {goods.Price}->{price} ({Cite(row)})");
                goods.Price = price;
                IggApplied(domain);
            }
            else IggConflict(domain, $"{name}: IGG price {price} vs {goods.Price} ({Cite(row)}{(IggTrusted(row) ? "" : ", later era")}): kept");
        }
        if (unknown > 0) IggNote(domain, $"{unknown} priced rows name no server item");
    }

    // ----------------------------------------------------------------- ships

    /// <summary>ships_found_igg (ac=60 ship tables, Apr 2009) against the hand-made ships.json classes (compare only).</summary>
    private void IggShips(List<ResearchRow> rows)
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(_gameFolder, "ships.json")));
        var classes = doc.RootElement.GetProperty("Classes").EnumerateArray().ToList();
        foreach (ResearchRow row in rows)
        {
            int kind = row.Text("kind") switch { "battle" => 0, "trading" => 1, "raiding" => 2, _ => -1 };
            if (kind < 0 || IggInt(row.Text("tier")) is not int tier) continue;
            JsonElement? cls = classes.Cast<JsonElement?>().FirstOrDefault(c => c!.Value.GetProperty("Kind").GetInt32() == kind && c.Value.GetProperty("Tier").GetInt32() == tier);
            if (cls == null) { IggNote("ships", $"{row.Text("name")} ({row.Text("kind")} {tier}): no class in ships.json"); continue; }
            var diffs = new List<string>();
            foreach ((string column, string field) in new[] { ("cannons", "Cannons"), ("hull", "Hull"), ("sail", "Sail"), ("sailors", "Sailors"), ("load", "Load"),
                         ("triangular_sail", "Triangular"), ("square_sail", "Square"), ("turning", "Turning") })
                if (IggInt(row.Text(column)) is int v && cls.Value.TryGetProperty(field, out JsonElement ours) && ours.GetInt32() != v)
                    diffs.Add($"{field} {v} vs {ours.GetInt32()}");
            if (diffs.Count == 0) IggConfirmed("ships");
            else IggConflict("ships", $"{row.Text("name")}: IGG {string.Join("; ", diffs)} ({Cite(row)}): ships.json is hand-made, kept");
        }
    }

    // ----------------------------------------------------------------- colonies

    /// <summary>colony_levels_found_igg (ac=199 "Leveling Rules", Jun 2009) against the hand-made colonies.json levels.</summary>
    private void IggColonies(List<ResearchRow> rows)
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(_gameFolder, "colonies.json")));
        var levels = doc.RootElement.GetProperty("Levels").EnumerateArray().ToDictionary(l => l.GetProperty("Level").GetInt32());
        foreach (ResearchRow row in rows)
        {
            if (IggInt(row.Text("port_level")) is not int level || !levels.TryGetValue(level, out JsonElement ours)) continue;
            var diffs = new List<string>();
            void Check(string label, int? igg, string field)
            {
                if (igg is int v && ours.TryGetProperty(field, out JsonElement o) && o.GetInt32() != v) diffs.Add($"{label} {v} vs {o.GetInt32()}");
            }
            Check("cooling minutes", IggInt(row.Text("cooling_minutes_before")), "CoolingMinutes");
            Check("main index", IggInt(row.Text("main_index_needed_from_previous_level")), "MainIndex");
            Check("other indices", IggInt(row.Text("other_indices_needed")), "OtherIndex");
            Match fund = Regex.Match(row.Text("requirements"), @"([\d,]+)\s*guild funds");
            Check("funds", fund.Success ? IggInt(fund.Groups[1].Value) : null, "Fund");
            if (diffs.Count == 0) IggConfirmed("colonies");
            else IggConflict("colonies", $"port level {level}: IGG 2009 {string.Join("; ", diffs)} ({Cite(row)}): colonies.json is hand-made, kept");
        }
    }

    // ----------------------------------------------------------------- route skills

    /// <summary>route_skills_found_igg ("Voyage Century Expansion: New Skills", ac=221, Feb 2009) against the client's tooltips
    /// (secB_skill_routes_and_work_stunts.csv, [high]): max level, SP, cooldown and duration compared; the client wins.</summary>
    private void IggRouteSkills(List<ResearchRow> rows)
    {
        string path = Path.Combine(_gameFolder, "research-070", "secB_skill_routes_and_work_stunts.csv");
        if (!File.Exists(path)) return;
        List<List<string>> cells = ResearchWorld070Tables.ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿'));
        List<string> header = cells[0];
        int nameCol = header.IndexOf("skill_name");
        var client = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (List<string> line in cells.Skip(1).Where(l => l.Count == header.Count))
        {
            string text = string.Join(" ; ", line);
            client.TryAdd(Norm(line[nameCol]), text);
        }
        static int? Num(string text, string pattern) => Regex.Match(text, pattern, RegexOptions.IgnoreCase) is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;
        foreach (ResearchRow row in rows)
        {
            string name = row.Text("skill");
            if (!client.TryGetValue(Norm(name), out string? tooltip)) { IggNote("route skills", $"{name} ({row.Text("group")}): not in the client tooltips"); continue; }
            var diffs = new List<string>();
            int? maxLevel = Num(tooltip, @"Highest\s+level\s*:\s*(\d+)");
            if (IggInt(row.Text("max_level")) is int ml && maxLevel is int cm && ml != cm) diffs.Add($"max level {ml} vs {cm}");
            int? sp = Num(tooltip, @"SP\s+cost\s*:?\s*(\d+)") ?? Num(tooltip, @"Cost\s+(\d+)\s*SP");
            if (Num(row.Text("sp"), @"(\d+)") is int isp && sp is int csp && isp != csp) diffs.Add($"SP {isp} vs {csp}");
            int? cd = Num(tooltip, @"cooldown\s*:?\s*(\d+)\s*sec") ?? Num(tooltip, @"cooldown\s*:?\s*(\d+)\s*min") * 60;
            int? icd = Num(row.Text("cooldown"), @"(\d+)\s*s") ?? Num(row.Text("cooldown"), @"(\d+)\s*min") * 60;
            if (icd is int a && cd is int b && a != b) diffs.Add($"cooldown {a}s vs {b}s");
            if (diffs.Count == 0) IggConfirmed("route skills");
            else IggConflict("route skills", $"{name}: IGG 2009 {string.Join("; ", diffs)} ({Cite(row)}): the 0.70 client tooltip wins");
        }
    }

    // ----------------------------------------------------------------- traders

    /// <summary>city_info_found_igg (ac=12 city pages, Feb 2009) and city_npcs_2007_found_igg (content.php?news_id=317, a
    /// 2007-03-29 city sheet on the official site): the goods each city's trader sells, compared with the server's stock.</summary>
    private void IggTraders(List<ResearchRow> rows, string column, string label)
    {
        foreach (ResearchRow row in rows)
        {
            string city = row.Text("place");
            string? place = EnPlace(city);
            List<NpcOut> traders = place == null ? new() : TradersOf(place);
            string goodsText = Regex.Replace(row.Text(column), @"(L\d+)(?=[A-Za-z])", "$1, ");
            if (goodsText.Length == 0 || goodsText == "none") continue;
            if (traders.Count == 0) { IggNote("traders", $"{city}: no trader of the server there ({label}: {goodsText})"); continue; }
            var stock = traders.SelectMany(t => t.Shop?.Values.SelectMany(l => l) ?? Enumerable.Empty<string>()).ToHashSet(StringComparer.Ordinal);
            var absent = new List<string>();
            var unknown = new List<string>();
            int listed = 0;
            foreach (Match m in Regex.Matches(goodsText, @"([A-Za-z'\- ]+?)\s*L\s*(\d+)"))
            {
                string good = m.Groups[1].Value.Trim().Trim(',').Trim();
                if (good.Length == 0) continue;
                string? key = EnGoodKey(good);
                if (key == null) { unknown.Add(good); continue; }
                listed++;
                if (!stock.Contains(key)) absent.Add(NameOf(key));
            }
            if (absent.Count == 0 && listed > 0) IggConfirmed("traders");
            else if (absent.Count > 0) IggConflict("traders", $"trader {place}: {label} has {string.Join(", ", absent)} not in our stock ({Cite(row)}): kept");
            if (unknown.Count > 0) IggNote("traders", $"trader {place}: unmatched {label} names {string.Join(", ", unknown)}");
        }
    }

    // ----------------------------------------------------------------- rules

    /// <summary>rules_found_igg: the guide's rules and numbers (sailing, skills, gathering, guilds, siege, treasure maps, ...),
    /// listed in research070.json for the server's hand-written rules; nothing is applied.</summary>
    private void IggRules(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows)
        {
            _iggRules.Add(new { Topic = row.Text("topic"), Rule = row.Text("rule"), Value = row.Text("value"), Unit = row.Text("unit"), Era = row.Text("era"), Source = Cite(row), Notes = row.Text("notes") });
            IggNote("rules", $"{row.Text("topic")}: {row.Text("rule")} = {row.Text("value")} {row.Text("unit")}".Trim());
        }
    }
}
