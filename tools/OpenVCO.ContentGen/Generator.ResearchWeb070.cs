using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// 0.70-era fan web sites (data/game/research-070/web, pages_read.csv): the French wikibook "Voyage Century Online"
/// (fr.wikibooks.org, written Jul 2008 - Mar 2009 by DJ K-Jtan; the revisions of 2009 are used, later edits are not), its
/// 2008-12-19 plant PDF on Wikimedia Commons, the French fan site swichblade.timewarp.free.fr/voyagecentury (2006-07:
/// creatures, city sheets, story quest list, skills), rpgloft (2007 overview), Wikipedia (release dates) and, as later-era
/// rows only, the 2014 DonanimHaber post and the IGG 2014 quest-line guide it links. cheatbook.de is VKen85's FAQ v0.20,
/// identical to data/game/fan/gamefaqs-vken85.json (nothing new). Runs after the forums-en pass, before the refit:
/// a value still guessed ([low]/[estimate]) is replaced by a 2007-2009 row; a sourced value is kept and a different web value
/// is a conflict; hand-made data (rules.json, server code) is only compared. What is applied: Ares/merchant quest rewards
/// still guessed, the wild plants of the planting districts the 2008 wiki documents, and the Zhigu fishing catches.
/// Counts: summary.json "0.70 research web ..."; details: research070.json Web. docs/content-sources.md.
/// </summary>
public sealed partial class Generator
{
    private readonly SortedDictionary<string, int> _webApplied = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _webConfirmed = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _webNotes = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _webConflicts = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _webTables = new(StringComparer.Ordinal);
    private readonly List<object> _webRules = new();

    private static readonly string[] WebDomains = { "quests", "plants", "gathering", "fishing", "npcs", "traders", "monsters", "ships", "rules" };

    private void WebApplied(string domain) => _webApplied[domain] = _webApplied.GetValueOrDefault(domain) + 1;
    private void WebConfirmed(string domain) => _webConfirmed[domain] = _webConfirmed.GetValueOrDefault(domain) + 1;

    private void WebNote(string domain, string text)
    {
        if (!_webNotes.TryGetValue(domain, out List<string>? list)) _webNotes[domain] = list = new List<string>();
        list.Add(text);
    }

    private void WebConflict(string domain, string text)
    {
        if (!_webConflicts.TryGetValue(domain, out List<string>? list)) _webConflicts[domain] = list = new List<string>();
        list.Add(text);
    }

    private object WebReport() => new
    {
        Tables = _webTables,
        Applied = _webApplied,
        Confirmed = _webConfirmed,
        Conflicts = _webConflicts,
        Notes = _webNotes,
        Rules = _webRules,
    };

    /// <summary>A web CSV as research rows (table name: file stem + "_web").</summary>
    private List<ResearchRow> WebTable(string folder, string file)
    {
        string path = Path.Combine(folder, file);
        var rows = new List<ResearchRow>();
        if (!File.Exists(path)) return rows;
        List<List<string>> cells = ResearchWorld070Tables.ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿'));
        if (cells.Count == 0) return rows;
        List<string> header = cells[0].Select(h => h.Trim()).ToList();
        string table = Path.GetFileNameWithoutExtension(file) + "_web";
        for (int i = 1; i < cells.Count; i++)
        {
            if (cells[i].Count < 2) continue;
            var row = new SortedDictionary<string, string>(StringComparer.Ordinal);
            for (int c = 0; c < header.Count; c++) row[header[c]] = c < cells[i].Count ? cells[i][c].Trim() : "";
            rows.Add(new ResearchRow(table, rows.Count, JsonSerializer.SerializeToElement(row)));
        }
        _webTables[table] = rows.Count;
        return rows;
    }

    /// <summary>Rows dated 2010 or later are a later era (AGENTS.md): listed, never applied.</summary>
    private static bool WebTrusted(ResearchRow row)
    {
        MatchCollection years = Regex.Matches(row.Text("post_date"), @"\b(20\d\d)\b");
        return years.Count == 0 || years.All(y => int.Parse(y.Groups[1].Value) <= 2009);
    }

    private static string WebCite(ResearchRow row) => Cite(row) + $" ({row.Text("post_date")}, {row.Text("author")})";

    private static int? WebInt(ResearchRow row, string column)
    {
        string text = Regex.Replace(row.Text(column), @"[\s,.]", "");
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : null;
    }

    private void ApplyResearchWeb070()
    {
        string folder = Path.Combine(_gameFolder, "research-070", "web");
        if (!Directory.Exists(folder)) { _notes.Add("0.70 research web (research-070/web/*.csv) missing: not applied"); return; }
        WebQuests(WebTable(folder, "quests_found.csv"));
        WebPlants(WebTable(folder, "plants_found.csv"));
        List<ResearchRow> gathering = WebTable(folder, "gathering_found.csv");
        WebGathering(gathering);
        WebFishing(gathering);
        List<ResearchRow> npcs = WebTable(folder, "npcs_found.csv");
        WebNpcs(npcs);
        WebTraders(npcs);
        WebMonsters(WebTable(folder, "monsters_found.csv"));
        WebShips(WebTable(folder, "ships_found.csv"));
        WebRules(WebTable(folder, "rules_found.csv"));
        WebTable(folder, "pages_read.csv");
        foreach (string domain in WebDomains)
            _notes.Add($"0.70 research web {domain}: {_webApplied.GetValueOrDefault(domain)} applied, {_webConfirmed.GetValueOrDefault(domain)} confirmed, "
                + $"{_webConflicts.GetValueOrDefault(domain)?.Count ?? 0} conflict(s), {_webNotes.GetValueOrDefault(domain)?.Count ?? 0} note(s)");
    }

    // ----------------------------------------------------------------- quests

    private static string WebShow(QuestOut q) => $"silver {q.Gold}, EXP {q.Experience} {q.Skill}, reputation {q.Reputation}, amity {q.Amity}";

    /// <summary>quests_found_web: the wikibook's Ares (warrior) and merchant quest tables (2008-2009), matched to our quests by
    /// city and giver role, then name, goods and count (column match). A reward still guessed takes the wiki's values; a
    /// sourced one (17173, StrategyWiki, IGG) is kept and every difference is a conflict. Rows without a quest id (the
    /// 2006-07 story quest list, the two repeatable fishing quests) are listed.</summary>
    private void WebQuests(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows)
        {
            string name = row.Text("quest_name");
            if (!int.TryParse(row.Text("quest_id"), out int id) || _quests.FirstOrDefault(q => q.Id == id) is not { } quest)
            {
                if (row.Text("kind") is "warrior" or "merchant" or "repeatable")
                    WebNote("quests", $"{row.Text("city")} '{name}' ({row.Text("kind")}): {row.Text("match")}; silver {row.Text("silver")}, EXP {row.Text("experience")}, reputation {row.Text("reputation")}, items {row.Text("items")} ({WebCite(row)})");
                continue;
            }
            int? silver = WebInt(row, "silver"), exp = WebInt(row, "experience"), rep = WebInt(row, "reputation"), amity = WebInt(row, "amity");
            string? skill = row.Text("experience_skill") is { Length: > 0 } s ? s : null;
            if (silver == null && exp == null && rep == null && amity == null) continue;
            bool guessed = RefitGuessed.IsMatch(quest.Source) && ExistingRewardTag(quest.Source) == null;
            if (guessed && WebTrusted(row))
            {
                string was = WebShow(quest);
                if (silver is int sv) quest.Gold = sv;
                if (exp is int ex)
                {
                    quest.Experience = ex;
                    if (skill != null) quest.Skill = skill;
                }
                if (rep is int rp) quest.Reputation = rp;
                if (amity is int am) quest.Amity = am;
                string text = $"rewards web ({WebShow(quest)}; was {was}; match: {row.Text("match")}): {WebCite(row)}";
                quest.Source = RefitGuessed.Replace(quest.Source, _ => text, 1);
                WebApplied("quests");
                continue;
            }
            var diffs = new List<string>();
            if (silver is int s2 && s2 != quest.Gold) diffs.Add($"silver {s2} vs {quest.Gold}");
            if (rep is int r2 && r2 != quest.Reputation) diffs.Add($"reputation {r2} vs {quest.Reputation}");
            if (amity is int a2 && a2 != quest.Amity) diffs.Add($"amity {a2} vs {quest.Amity}");
            if (exp is int e2)
            {
                int ours = skill == null || skill == quest.Skill ? quest.Experience : quest.SkillRewards?.GetValueOrDefault(skill) ?? 0;
                if (ours != e2) diffs.Add($"EXP {e2}{(skill == null ? "" : " " + skill)} vs {ours}");
            }
            if (diffs.Count == 0) WebConfirmed("quests");
            else WebConflict("quests", $"{id} '{quest.Name}' (wiki '{name}', {row.Text("city")}): wiki {string.Join("; ", diffs)} ({WebCite(row)}): kept the sourced values ({Regex.Match(quest.Source, @"rewards[^:;]*").Value})");
        }
    }

    // ----------------------------------------------------------------- plants

    /// <summary>plants_found_web: the wikibook / PDF table of wild plants (2008-12, name, level, places) and the 2006-07 city
    /// sheets. The agricultural district of a town the sources document gets those plants (crop level = the wiki level) in place
    /// of its "yields by level [low]" list of every plant; the districts no 2007-2009 source documents keep theirs. The
    /// planting rules of the server (Crops070) are hand-written: their levels are compared in the notes.</summary>
    private void WebPlants(List<ResearchRow> rows)
    {
        var byPlace = new SortedDictionary<string, SortedDictionary<string, (int Level, string Cite)>>(StringComparer.Ordinal);
        var levelOf = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (ResearchRow row in rows.Where(r => r.Text("item").Length > 0 && WebInt(r, "level") is int))
            levelOf[row.Text("item")] = WebInt(row, "level")!.Value;
        foreach (ResearchRow row in rows)
        {
            string item = row.Text("item");
            if (item.Length == 0) continue;
            if (!KnownItem(item)) { WebNote("plants", $"{row.Text("plant")}: item {item} unknown to the server"); continue; }
            if (!levelOf.TryGetValue(item, out int level)) { WebNote("plants", $"{row.Text("plant")} ({row.Text("places")}): no level"); continue; }
            foreach (string raw in row.Text("places").Split(';'))
            {
                string? place = EnPlace(raw.Trim());
                if (place == null) continue;
                if (!byPlace.TryGetValue(place, out var set)) byPlace[place] = set = new(StringComparer.Ordinal);
                set.TryAdd(item, (level, Cite(row)));
            }
        }
        foreach (NodeOut node in _nodes.Where(n => n.Skill == "SKILL_PLANTING"))
        {
            string place = PlaceOfScene(node.Scene);
            if (!byPlace.TryGetValue(place, out var plants))
            {
                WebNote("plants", $"{place} agricultural district {node.Id}: no 2007-2009 web source lists its wild plants: kept ({Regex.Match(node.Source, @"yields[^;]*").Value})");
                continue;
            }
            var documented = plants.Select(p => new YieldOut { Item = p.Key, Level = p.Value.Level }).OrderBy(y => y.Level).ThenBy(y => y.Item, StringComparer.Ordinal).ToList();
            string names = string.Join(", ", documented.Select(y => $"{NameOf(y.Item)} ({y.Level})"));
            if (!node.Source.Contains("yields by level [low]", StringComparison.Ordinal))
            {
                bool same = documented.All(d => node.Yields.Any(y => y.Item == d.Item && y.Level == d.Level));
                if (same) WebConfirmed("plants"); else WebConflict("plants", $"{place} {node.Id}: web plants {names} vs ours {string.Join(", ", node.Yields.Select(y => $"{NameOf(y.Item)} ({y.Level})"))}: kept");
                continue;
            }
            node.Yields = documented;
            string cites = string.Join("; ", plants.Values.Select(p => p.Cite).Distinct().Take(3));
            node.Source = node.Source.Replace("yields by level [low]", $"wild plants {names} (research web: {cites})");
            WebApplied("plants");
        }
    }

    // ----------------------------------------------------------------- gathering

    /// <summary>gathering_found_web timber / mining rows: the wikibook level bands (2009-02) and the 2006-07 city sheets
    /// against the documented band of our district nodes.</summary>
    private void WebGathering(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows.Where(r => r.Text("skill") is "SKILL_MINING" or "SKILL_LUMBER"))
        {
            Match band = Regex.Match(row.Text("resource_level"), @"(\d+)\s*to\s*(\d+)");
            if (!band.Success) continue;
            string? place = EnPlace(row.Text("place"));
            string skill = row.Text("skill");
            var nodes = place == null ? new List<NodeOut>() : _nodes.Where(n => n.Skill == skill && PlaceOfScene(n.Scene) == place).ToList();
            if (nodes.Count == 0) { WebNote("gathering", $"{row.Text("place")} {skill} {band.Value}: no node of the server there ({WebCite(row)})"); continue; }
            foreach (NodeOut node in nodes)
            {
                Match ours = Regex.Match(node.Source, @"material levels (\d+)-(\d+)");
                if (!ours.Success) { WebNote("gathering", $"{node.Id} {skill}: web band {band.Value}, ours undocumented ({WebCite(row)})"); continue; }
                if (ours.Groups[1].Value == band.Groups[1].Value && ours.Groups[2].Value == band.Groups[2].Value)
                {
                    WebConfirmed("gathering");
                    if (!node.Source.Contains("research web", StringComparison.Ordinal))
                        node.Source += $"; levels confirmed by research web {row.Table} #{row.Index} ({row.Text("post_date")}) [medium]";
                }
                else WebConflict("gathering", $"{node.Id} {skill}: web band {band.Value} vs ours {ours.Groups[1].Value}-{ours.Groups[2].Value} ({WebCite(row)}): kept");
            }
        }
    }

    /// <summary>gathering_found_web fishing rows (wikibook fishing table, 2009-03): the catches of the offshore scenes. A scene
    /// whose catches were still [low] takes them; the sourced ones (StrategyWiki 2009) are compared.</summary>
    private void WebFishing(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows.Where(r => r.Text("skill") == "SKILL_HALIEUTICS"))
        {
            string? place = EnPlace(row.Text("place"));
            var nodes = place == null ? new List<NodeOut>() : _nodes.Where(n => n.Skill == "SKILL_HALIEUTICS" && PlaceOfScene(n.Scene) == place).ToList();
            if (nodes.Count == 0) { WebNote("fishing", $"{row.Text("place")}: no fishing ground of the server there"); continue; }
            var catches = new List<YieldOut>();
            var unknown = new List<string>();
            foreach (string raw in row.Text("yields").Split(';'))
            {
                Match m = Regex.Match(raw.Trim(), @"^(.+?)\s*\((\d+)\)$");
                if (!m.Success) continue;
                string? key = ResearchItemKey(m.Groups[1].Value.Trim()) ?? ResearchItemKey(Regex.Replace(m.Groups[1].Value, @"^Seahorse$", "Sea horse"));
                if (key == null || !KnownItem(key)) { unknown.Add(m.Groups[1].Value.Trim()); continue; }
                catches.Add(new YieldOut { Item = key, Level = int.Parse(m.Groups[2].Value) });
            }
            if (unknown.Count > 0) WebNote("fishing", $"{place}: fish not known to the server: {string.Join(", ", unknown)}");
            foreach (NodeOut node in nodes)
            {
                if (node.Source.Contains("catches by level", StringComparison.Ordinal))
                {
                    var missing = catches.Where(c => !node.Yields.Any(y => y.Item == c.Item && y.Level == c.Level)).Select(c => $"{NameOf(c.Item)} ({c.Level})").ToList();
                    if (missing.Count == 0) WebConfirmed("fishing");
                    else WebConflict("fishing", $"{node.Id} {place}: the wiki has {string.Join(", ", missing)} not in our catches ({string.Join(", ", node.Yields.Select(y => $"{NameOf(y.Item)} ({y.Level})"))}) ({WebCite(row)}): kept");
                    continue;
                }
                if (catches.Count < 2 || !WebTrusted(row)) { WebNote("fishing", $"{node.Id} {place}: catches not resolved"); continue; }
                int lowest = catches.Min(c => c.Level);
                var kept = node.Yields.Where(y => y.Level < lowest && catches.All(c => c.Item != y.Item)).ToList();
                node.Yields = catches.Concat(kept).OrderBy(y => y.Level).ThenBy(y => y.Item, StringComparer.Ordinal).ToList();
                node.Source = node.Source.Replace("the whole scene is a fishing ground [low]", "the whole scene is a fishing ground [low: no spots]")
                    + $"; catches by level '{row.Text("yields")}': {WebCite(row)}"
                    + (kept.Count > 0 ? "; kept below level " + lowest + ": " + string.Join(", ", kept.Select(y => NameOf(y.Item))) + " [low]" : "");
                WebApplied("fishing");
            }
        }
    }

    // ----------------------------------------------------------------- npcs and traders

    /// <summary>npcs_found_web: the wikibook authenticators (2009-02), treasure map identifiers and the Alexandria start NPCs,
    /// looked up by name in their port; coordinates are listed only (the wiki's are the in-game map readout, ours scene units).</summary>
    private void WebNpcs(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows.Where(r => r.Text("role") != "Trader"))
        {
            string name = row.Text("npc_name");
            string? place = EnPlace(row.Text("port"));
            List<NpcOut> found = place == null ? new() : _npcs.Where(n => PlaceOfScene(n.Scene) == place
                && (n.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || n.Role.Equals(name, StringComparison.OrdinalIgnoreCase))).ToList();
            if (found.Count > 0) WebConfirmed("npcs");
            else WebNote("npcs", $"{name} ({row.Text("role")}, {row.Text("port")} {row.Text("location_description")} {row.Text("coordinates")}): no NPC of that name there ({WebCite(row)})");
        }
    }

    /// <summary>npcs_found_web Trader rows: the six goods (with level) of each 2006-07 city sheet against our traders' stock.</summary>
    private void WebTraders(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows.Where(r => r.Text("role") == "Trader" && r.Text("shop_items").Length > 0))
        {
            string? place = EnPlace(row.Text("port"));
            List<NpcOut> traders = place == null ? new() : TradersOf(place);
            if (traders.Count == 0) { WebNote("traders", $"{row.Text("port")}: no trader of the server there"); continue; }
            var stock = traders.SelectMany(t => t.Shop?.Values.SelectMany(l => l) ?? Enumerable.Empty<string>()).ToHashSet(StringComparer.Ordinal);
            var listed = new List<string>();
            var unknown = new List<string>();
            foreach (string part in row.Text("shop_items").Split(','))
            {
                string good = Regex.Replace(part, @"\s*L\d+\s*$", "").Trim();
                if (good.Length == 0) continue;
                string? key = EnGoodKey(good) ?? EnGoodKey(CultureInfo.InvariantCulture.TextInfo.ToTitleCase(good));
                if (key == null) unknown.Add(good); else listed.Add(key);
            }
            var absent = listed.Where(k => !stock.Contains(k)).Select(NameOf).ToList();
            if (absent.Count == 0 && listed.Count > 0) WebConfirmed("traders");
            else if (absent.Count > 0) WebConflict("traders", $"trader {place}: the 2006-07 sheet has {string.Join(", ", absent)} not in our stock ({WebCite(row)}): kept");
            if (unknown.Count > 0) WebNote("traders", $"trader {place}: unmatched names {string.Join(", ", unknown)}");
        }
    }

    // ----------------------------------------------------------------- monsters, ships

    /// <summary>monsters_found_web: the 2006-07 creature list (name, 0-10 band, area): names looked up among our spawns.</summary>
    private void WebMonsters(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows)
        {
            string name = row.Text("monster_name");
            List<MonsterOut> spawns = SpawnsNamed(name);
            if (spawns.Count == 0) spawns = V3Spawns(name);
            if (spawns.Count > 0)
            {
                WebConfirmed("monsters");
                int band = WebInt(row, "level_band") ?? -1;
                int lo = spawns.Min(s => s.Level), hi = spawns.Max(s => s.Level);
                if (band >= 0 && (hi < band * 10 - 10 || lo > band * 10 + 19))
                    WebNote("monsters", $"{name} ({row.Text("area")}): site band {band} vs our level {lo}-{hi} (band is about a tenth of the level) ({WebCite(row)})");
            }
            else WebNote("monsters", $"{name} ({row.Text("area")}, band {row.Text("level_band")}): no spawn of that name ({WebCite(row)})");
        }
    }

    /// <summary>ships_found_web: the 2006-07 city sheets' "Ship rebuild" levels against the rebuild ports of our ship types.</summary>
    private void WebShips(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows)
        {
            string text = row.Text("rebuild_levels");
            string? place = EnPlace(row.Text("port"));
            var tiers = _shipTypes.Where(s => place != null && s.Ports.Contains(place)).Select(s => s.Tier).Distinct().OrderBy(t => t).ToList();
            if (text == "none")
            {
                if (tiers.Count > 0) WebNote("ships", $"{row.Text("port")}: the 2006-07 sheet lists no rebuild (site unfinished?), ours rebuilds tiers {string.Join(",", tiers)}: kept");
                continue;
            }
            var levels = Regex.Matches(text, @"\d+").Select(m => int.Parse(m.Value)).ToList();
            var missing = levels.Where(l => !tiers.Contains(l)).ToList();
            if (missing.Count == 0) WebConfirmed("ships");
            else WebConflict("ships", $"{row.Text("port")}: the 2006-07 sheet rebuilds level {string.Join(",", missing)}, ours tiers {string.Join(",", tiers)} ({WebCite(row)}): kept");
        }
    }

    // ----------------------------------------------------------------- rules

    /// <summary>rules_found_web: the wikibook noble table against rules.json Nobility, the treasure combine costs against the
    /// 1,500 x pieces^2 rule of the treasure-guide-2008 step, the planting time against Crops070 (server code); the rest is
    /// listed with its era (research070.json Web.Rules).</summary>
    private void WebRules(List<ResearchRow> rows)
    {
        JsonElement rules = ReadJson("rules.json");
        JsonElement nobility = rules.GetProperty("Nobility");
        int Int(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) ? v.GetInt32() : -1;
        foreach (ResearchRow row in rows)
        {
            string topic = row.Text("topic"), rule = row.Text("rule");
            string verdict = "listed";
            Match noble = Regex.Match(rule, @"^noble level (\d+): reputation$");
            Match combine = Regex.Match(rule, @"^treasure map combine: (\d+) pieces$");
            if (noble.Success && WebInt(row, "value") is int rep)
            {
                int level = int.Parse(noble.Groups[1].Value);
                long ours = (long)Int(nobility, "ReputationFactor") * level * level * level * level;
                Match fee = Regex.Match(row.Text("notes"), @"silver (\d+)");
                Match amity = Regex.Match(row.Text("notes"), @"amity (\d+)");
                long oursFee = (long)Int(nobility, "FeeFactor") * level * level * level * level;
                int oursAmity = Int(nobility, "AmityBase") + Int(nobility, "AmityStep") * level;
                verdict = ours == rep && (!fee.Success || long.Parse(fee.Groups[1].Value) == oursFee) && (!amity.Success || int.Parse(amity.Groups[1].Value) == oursAmity)
                    ? $"confirmed: rules.json Nobility (reputation {ours}, fee {oursFee}, amity {oursAmity})"
                    : $"conflict: rules.json Nobility gives reputation {ours}, fee {oursFee}, amity {oursAmity}";
            }
            else if (combine.Success && WebInt(row, "value") is int cost)
            {
                int pieces = int.Parse(combine.Groups[1].Value);
                int at = pieces == 60 ? 50 : pieces;
                verdict = 1500L * at * at == cost
                    ? $"confirmed: 1,500 x {at}^2 (treasure-guide-2008 step, treasures.json Rules.CostPerPieceSquared)" + (pieces == 60 ? "; the wiki prints 60 pieces for the 50-piece price" : "")
                    : $"conflict: 1,500 x {at}^2 = {1500L * at * at}";
            }
            else if (topic == "treasure" && rule == "Explore (dig) cost") verdict = "confirmed: treasures.json Rules.ExploreSp 20 (treasure-guide-2008 step)";
            else if (topic == "treasure" && rule == "map identifier fee") verdict = "confirmed: treasures.json Rules.AuthenticateCost 200,000 (treasure-guide-2008 step); identifier names differ from the client's (Pamafes, Adatol, Philhouse, Cathelin, Butcher Li): the client's are kept";
            else if (topic == "planting") verdict = "conflict: Crops070.GrowSeconds 20 minutes (17173 guide 14 [high], server code): kept";
            if (!WebTrusted(row)) verdict = "later era: " + verdict;
            if (verdict.StartsWith("confirmed", StringComparison.Ordinal)) WebConfirmed("rules");
            else if (verdict.StartsWith("conflict", StringComparison.Ordinal)) WebConflict("rules", $"{topic}: {rule}: {verdict} ({WebCite(row)})");
            _webRules.Add(new { Topic = topic, Rule = rule, Value = row.Text("value"), Unit = row.Text("unit"), Verdict = verdict, Posted = row.Text("post_date"), Author = row.Text("author"), Source = Cite(row) });
        }
    }
}
