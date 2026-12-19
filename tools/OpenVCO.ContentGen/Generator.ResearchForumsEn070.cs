using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// English community forums of 2007-2009 (data/game/research-070/forums-en, REPORT.md): the Zephyrus guild forum
/// (zephyrus.forumotion.com, guide posts of Feb-Jul 2008 by mark03 / vizoere, many copied from the IGG forum) and the
/// mmorpg.com Voyage Century category (pages 1-10, threads of Oct 2006 - 2012). Every row keeps its post date and author;
/// a row whose post is dated 2010 or later is a later-era row and never changes data. Runs after the v5 and Russian-forum
/// passes, before the refit: a value still guessed ([low]/[estimate]/icon tier/later wiki) is replaced by a 2007-2009 row;
/// a sourced value is kept and a different forum value is a conflict; hand-made data (data/game/*.json) is only compared.
/// What is applied: trade-good weight/level where ours is the later wiki's (Emerald), the skill tutor cap of ports our
/// curated list lacked (Lisbon), and the reward of story steps the guide shows paying nothing (whole reward at the end).
/// Counts: summary.json "0.70 research forums-en ..."; details: research070.json ForumsEn. docs/content-sources.md.
/// </summary>
public sealed partial class Generator
{
    private readonly SortedDictionary<string, int> _enApplied = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _enConfirmed = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _enNotes = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _enConflicts = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _enTables = new(StringComparer.Ordinal);
    private readonly List<object> _enRules = new();

    private static readonly string[] EnDomains = { "trade goods", "traders", "tutors", "quests", "ships", "items", "rules", "drops", "monsters", "treasure" };

    private void EnApplied(string domain) => _enApplied[domain] = _enApplied.GetValueOrDefault(domain) + 1;
    private void EnConfirmed(string domain) => _enConfirmed[domain] = _enConfirmed.GetValueOrDefault(domain) + 1;

    private void EnNote(string domain, string text)
    {
        if (!_enNotes.TryGetValue(domain, out List<string>? list)) _enNotes[domain] = list = new List<string>();
        list.Add(text);
    }

    private void EnConflict(string domain, string text)
    {
        if (!_enConflicts.TryGetValue(domain, out List<string>? list)) _enConflicts[domain] = list = new List<string>();
        list.Add(text);
    }

    private object ForumsEnReport() => new
    {
        Tables = _enTables,
        Applied = _enApplied,
        Confirmed = _enConfirmed,
        Conflicts = _enConflicts,
        Notes = _enNotes,
        Rules = _enRules,
    };

    /// <summary>A forums-en CSV as research rows (table name: file stem + "_en").</summary>
    private List<ResearchRow> EnTable(string folder, string file)
    {
        string path = Path.Combine(folder, file);
        var rows = new List<ResearchRow>();
        if (!File.Exists(path)) return rows;
        List<List<string>> cells = ResearchWorld070Tables.ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿'));
        if (cells.Count == 0) return rows;
        List<string> header = cells[0].Select(h => h.Trim()).ToList();
        string table = Path.GetFileNameWithoutExtension(file) + "_en";
        for (int i = 1; i < cells.Count; i++)
        {
            if (cells[i].Count < 2) continue;
            var row = new SortedDictionary<string, string>(StringComparer.Ordinal);
            for (int c = 0; c < header.Count; c++) row[header[c]] = c < cells[i].Count ? cells[i][c].Trim() : "";
            rows.Add(new ResearchRow(table, rows.Count, JsonSerializer.SerializeToElement(row)));
        }
        _enTables[table] = rows.Count;
        return rows;
    }

    /// <summary>Posts dated 2010 or later are a later era (AGENTS.md): listed, never applied.</summary>
    private static bool EnTrusted(ResearchRow row)
    {
        MatchCollection years = Regex.Matches(row.Text("post_date"), @"\b(20\d\d)\b");
        return years.Count == 0 || years.All(y => int.Parse(y.Groups[1].Value) <= 2009);
    }

    private static string EnCite(ResearchRow row) => Cite(row) + $" (post {row.Text("post_date")}, {row.Text("author")})";

    private void ApplyResearchForumsEn070()
    {
        string folder = Path.Combine(_gameFolder, "research-070", "forums-en");
        if (!Directory.Exists(folder)) { _notes.Add("0.70 research forums-en (research-070/forums-en/*.csv) missing: not applied"); return; }
        EnTradeGoods(EnTable(folder, "trade_goods_found.csv"));
        List<ResearchRow> npcs = EnTable(folder, "npcs_found.csv");
        EnTutors(npcs);
        EnTraders(npcs);
        EnLeaders(npcs);
        EnQuests(EnTable(folder, "quests_found.csv"));
        EnShips(EnTable(folder, "ships_found.csv"));
        EnItems(EnTable(folder, "items_found.csv"));
        List<ResearchRow> rules = EnTable(folder, "rules_found.csv");
        EnRules(rules);
        EnTreasure(rules);
        EnCreatures(EnTable(folder, "monsters_found.csv"), EnTable(folder, "drops_found.csv"));
        EnTable(folder, "pages_read.csv");
        foreach (string domain in EnDomains)
            _notes.Add($"0.70 research forums-en {domain}: {_enApplied.GetValueOrDefault(domain)} applied, {_enConfirmed.GetValueOrDefault(domain)} confirmed, "
                + $"{_enConflicts.GetValueOrDefault(domain)?.Count ?? 0} conflict(s), {_enNotes.GetValueOrDefault(domain)?.Count ?? 0} note(s)");
    }

    // ----------------------------------------------------------------- trade goods

    /// <summary>Forum spellings of trade goods -> the 0.70 client names.</summary>
    private static readonly Dictionary<string, string> EnGoodsAliases = new(StringComparer.Ordinal)
    {
        ["bear gallbladder"] = "Bear's Gallbladder", ["chinese medicine liquer"] = "Chinese Medical Liquor", ["chinese medicine wine"] = "Chinese Medical Liquor",
        ["ivory crafts"] = "Ivory Carving", ["lichi"] = "Lichee", ["lychee"] = "Lichee", ["scorpion poison"] = "Scorpion Venom", ["snake gallbladder"] = "Snake Gall",
        ["sword ornament"] = "Sword Ornaments", ["sword ornamentm"] = "Sword Ornaments", ["vegetable"] = "Vegetables", ["western medicine liqueur"] = "Western Medical Liquor",
        ["western medical liquor"] = "Western Medical Liquor", ["wood carvings"] = "Wood Carving", ["woodcarving"] = "Wood Carving", ["barley bree"] = "Whiskey",
        ["aquavit"] = "Brandy", ["bee"] = "Honey", ["wheal oil"] = "Whale Oil", ["cotton goods"] = "Cotton Fabric", ["attar"] = "Rose Oil", ["case"] = "Chest",
        ["paddy"] = "Rice", ["isatis"] = "Isatis Root", ["woad"] = "Isatis Root", ["trillium tschonoskii"] = "Pure White Lotus", ["american ginseng"] = "Ginseng", ["antique"] = "Antiques", ["spice"] = "Spices",
        ["bear s gallbladder"] = "Bear's Gallbladder", ["bear抯 gallbladder"] = "Bear's Gallbladder", ["bronze ware"] = "Bronzeware", ["goldware"] = "Goldware",
    };

    private string? EnGoodKey(string name)
    {
        string n = Norm(name);
        if (FindBale(name) is { } bale) return bale.Key;
        if (EnGoodsAliases.TryGetValue(n, out string? alias) && FindBale(alias) is { } b2) return b2.Key;
        if (EnGoodsAliases.TryGetValue(name.Trim().ToLowerInvariant(), out alias) && FindBale(alias) is { } b3) return b3.Key;
        return null;
    }

    private List<NpcOut> TradersOf(string place) => _npcs.Where(n => n.Role == "Trader" && PlaceOfScene(n.Scene) == place).ToList();

    private string? EnPlace(string city) => FindPlace(city) ?? FindPlace(city switch
    {
        "Alexandria" => "Alexander", "Lunada" => "Luanda", "Melacca" => "Malacca", "Semerang" => "Semarang", "Crete Island" => "Crete", "Corsica Island" => "Corsica",
        "Libson" => "Lisbon", "Madiera" => "Madeira", _ => city,
    });

    /// <summary>
    /// trade_goods_found_en (Zephyrus "EXACT LOCATIONS OF GOODS", 2008-02-17): "name weight - level cities". Weight and level
    /// are compared with the server's props; where our level/weight come from the later wiki (fandom, [low-medium]) or the icon
    /// tier, the 2008 values replace them and a price estimated from the level is re-estimated by the same rule. Each buy city
    /// is checked against the city's Trader stock (sourced 2007 FAQ / 17173 lists: a missing pair is a conflict, kept).
    /// </summary>
    private void EnTradeGoods(List<ResearchRow> rows)
    {
        int pairsOk = 0;
        var missingPairs = new List<string>();
        foreach (ResearchRow row in rows)
        {
            string name = row.Text("good_name");
            string? key = EnGoodKey(name);
            if (key == null) { EnNote("trade goods", $"{name}: no trade good of that name"); continue; }
            int? weight = Whole(row.Text("weight")), level = Whole(row.Text("goods_level"));
            if (HandHasProps(key) && _handProps.GetProperty(key) is var hand)
            {
                int handWeight = hand.TryGetProperty("Weight", out JsonElement hw) ? hw.GetInt32() : 0, handLevel = hand.TryGetProperty("Level", out JsonElement hl) ? hl.GetInt32() : 0;
                if ((weight == null || weight == handWeight) && (level == null || level == handLevel)) EnConfirmed("trade goods");
                else EnConflict("trade goods", $"{name}: forum weight {weight} level {level} vs hand-made itemprops.json {handWeight} / {handLevel} ({EnCite(row)}): kept");
            }
            else if (!_itemProps.TryGetValue(key, out Dictionary<string, object>? props))
            {
                EnNote("trade goods", $"{name} ({key}): no props");
                continue;
            }
            else EnCompareGood(row, name, key, weight, level, props);
            EnBuyCities(row, name, key, ref pairsOk, missingPairs);
        }
        _enConfirmed["traders"] = _enConfirmed.GetValueOrDefault("traders") + pairsOk;
        if (missingPairs.Count > 0)
            EnConflict("traders", $"{missingPairs.Count} good@city pairs of the 2008 goods list are not in the city's trader stock (2007 FAQ / 17173 lists kept): {string.Join("; ", missingPairs)}");
    }

    private void EnCompareGood(ResearchRow row, string name, string key, int? weight, int? level, Dictionary<string, object> props)
    {
        int ourWeight = Convert.ToInt32(props.GetValueOrDefault("Weight") ?? 0, CultureInfo.InvariantCulture);
        int ourLevel = Convert.ToInt32(props.GetValueOrDefault("Level") ?? 0, CultureInfo.InvariantCulture);
        string source = _goodsSources.GetValueOrDefault(key) ?? "";
        bool same = (weight == null || weight == ourWeight) && (level == null || level == ourLevel);
        if (same) EnConfirmed("trade goods");
        else if (EnTrusted(row) && Regex.IsMatch(source, @"level (?:fandom|icon tier)") && !Regex.IsMatch(source, @"weight [^;]*\[(?:high|medium)\]"))
        {
            var changes = new List<string>();
            if (level is int lv && lv != ourLevel)
            {
                props["Level"] = lv;
                changes.Add($"level {ourLevel}->{lv}");
                Match formula = Regex.Match(source, @"price: estimated from level \d+ \[(formula 30\+45\*level|FAQ median per level), low\]");
                if (formula.Success && _goods.TryGetValue(key, out GoodsOut? goods))
                {
                    int price = 30 + 45 * lv;
                    if (formula.Groups[1].Value.StartsWith("FAQ", StringComparison.Ordinal))
                    {
                        var peers = _goodsSources.Where(s => s.Key != key && s.Value.Contains("FAQ buy price", StringComparison.Ordinal)
                                && _itemProps.TryGetValue(s.Key, out var p) && Convert.ToInt32(p.GetValueOrDefault("Level") ?? 0, CultureInfo.InvariantCulture) == lv)
                            .Select(s => _goods.TryGetValue(s.Key, out GoodsOut? g) ? g.Price : 0).Where(p => p > 0).OrderBy(p => p).ToList();
                        if (peers.Count > 0) price = peers[peers.Count / 2];
                    }
                    changes.Add($"price {goods.Price}->{price} (re-estimated from level {lv} [low])");
                    goods.Price = price;
                }
            }
            if (weight is int w && w != ourWeight)
            {
                props["Weight"] = w;
                changes.Add($"weight {ourWeight}->{w}");
            }
            _goodsSources[key] = source + $"; forums-en ({string.Join(", ", changes)}): {EnCite(row)} (the 2008 English list over the later wiki)";
            EnApplied("trade goods");
        }
        else EnConflict("trade goods", $"{name}: forum weight {weight} level {level} vs ours {ourWeight} / {ourLevel} ({EnCite(row)}): kept ({Regex.Match(source, @"level [^;]*").Value})");
    }

    private void EnBuyCities(ResearchRow row, string name, string key, ref int pairsOk, List<string> missingPairs)
    {
        foreach (string city in row.Text("buy_cities").Split(';').Select(c => c.Trim()).Where(c => c.Length > 0))
        {
            string? place = EnPlace(city);
            List<NpcOut> traders = place == null ? new() : TradersOf(place);
            if (traders.Count == 0) { EnNote("traders", $"{name} @ {city}: no trader of the server there"); continue; }
            if (traders.Any(t => t.Shop?.Values.Any(l => l.Contains(key)) == true)) pairsOk++;
            else missingPairs.Add($"{name} @ {place}");
        }
    }

    /// <summary>npcs_found_en Trader rows (Zephyrus "INFORMATIONS IN CITIES", 2008-02-17): six goods per city, compared with the
    /// trader stock; a city whose six goods all match is confirmed, the others are conflicts (stock kept).</summary>
    private void EnTraders(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows.Where(r => r.Text("role") == "Trader"))
        {
            string city = row.Text("port");
            string? place = EnPlace(city);
            List<NpcOut> traders = place == null ? new() : TradersOf(place);
            if (traders.Count == 0) { EnNote("traders", $"{city}: no trader of the server there"); continue; }
            var stock = traders.SelectMany(t => t.Shop?.Values.SelectMany(l => l) ?? Enumerable.Empty<string>()).ToHashSet(StringComparer.Ordinal);
            var listed = new List<string>();
            var unknown = new List<string>();
            foreach (Match m in Regex.Matches(row.Text("shop_items"), @"([A-Za-z'抯\- ]+?)\s*L?\s*(\d+)"))
            {
                string good = m.Groups[1].Value.Trim().Trim(',').Trim();
                if (good.Length == 0) continue;
                string? key = EnGoodKey(good);
                if (key == null) unknown.Add(good); else listed.Add(key);
            }
            var absent = listed.Where(k => !stock.Contains(k)).Select(NameOf).ToList();
            if (absent.Count == 0 && listed.Count > 0) EnConfirmed("traders");
            else if (absent.Count > 0) EnConflict("traders", $"trader {place}: 2008 list has {string.Join(", ", absent)} not in our stock ({string.Join(", ", stock.Select(NameOf))}) ({EnCite(row)}): kept");
            if (unknown.Count > 0) EnNote("traders", $"trader {place}: unmatched 2008 names {string.Join(", ", unknown)}");
        }
    }

    // ----------------------------------------------------------------- skill tutors

    /// <summary>Ports Curated.TutorStuntCap lists from VKen85 Feb 2007 + Tristan [high]; every other port is its 10 default [low].</summary>
    private static readonly HashSet<string> EnCuratedTutorPlaces = new(StringComparer.OrdinalIgnoreCase)
    {
        "Athens", "Alexander", "Beirut", "Istanbul", "Tripoli", "Venice", "Genoa", "Barcelona", "Algiers", "Seville", "London", "Hamburg", "Oslo",
        "Stockholm", "Reykjavik", "Madeira", "Las Palmas", "Aden", "Quanzhou", "Nagasaki", "Edo",
    };

    /// <summary>npcs_found_en Skill Tutor rows (Zephyrus "STUNT POINTS" quoting JandraEline's guide, 2008-02-17): the highest
    /// stunt level each port's tutor trains. Ports our curated 2007 list names keep theirs (a different 2008 cap is a conflict);
    /// a port that only had the 10 default takes the 2008 cap.</summary>
    private void EnTutors(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows.Where(r => r.Text("role") == "Skill Tutor"))
        {
            Match capText = Regex.Match(row.Text("notes"), @"stunt_cap=(\d+)");
            if (!capText.Success) continue;
            int cap = int.Parse(capText.Groups[1].Value);
            string city = row.Text("port");
            string? place = EnPlace(city);
            var tutors = place == null ? new List<NpcOut>() : _npcs.Where(n => n.Role == "Skill Tutor" && PlaceOfScene(n.Scene) == place).ToList();
            if (tutors.Count == 0) { EnNote("tutors", $"{city}: no skill tutor of the server there (cap {cap})"); continue; }
            foreach (NpcOut tutor in tutors)
            {
                if (tutor.StuntCap == cap) { EnConfirmed("tutors"); continue; }
                if (EnCuratedTutorPlaces.Contains(place!) || !EnTrusted(row))
                {
                    EnConflict("tutors", $"{place}: 2008 tutor cap {cap} vs ours {tutor.StuntCap} (VKen85 Feb 2007 + Tristan [high]) ({EnCite(row)}): kept");
                    continue;
                }
                tutor.ShopSources ??= new Dictionary<string, string>();
                tutor.ShopSources["StuntCap"] = $"stunt cap {tutor.StuntCap}->{cap}: forums-en {EnCite(row)} (was the 10 default [low])";
                tutor.StuntCap = cap;
                EnApplied("tutors");
            }
        }
    }

    // Apply proven positions after allocating estimated spots so moving the king
    // doesn't reshuffle the Friendship ambassador and Traveling Explorer.
    private readonly List<(NpcOut Npc, float X, float Z, int Facing)> _leaderPositions = new();

    private void PlaceCityLeaders()
    {
        foreach (var (npc, x, z, facing) in _leaderPositions)
        {
            var at = _scenes[npc.Scene].Ground(x, z, npc.Y);
            (npc.X, npc.Y, npc.Z, npc.Facing) = (R2(at.X), R2(at.Y), R2(at.Z), facing);
        }
    }

    /// <summary>Confirm the Zephyrus leaders by name and port. Only use a position verified on the city map.</summary>
    private void EnLeaders(List<ResearchRow> rows)
    {
        var absent = new List<string>();
        foreach (ResearchRow row in rows.Where(r => r.Text("role").StartsWith("City leader", StringComparison.Ordinal)))
        {
            string name = row.Text("npc_name");
            string? place = EnPlace(Regex.Replace(row.Text("port"), @"\s*/.*$", ""));
            // The 2009 Athens roster identifies Aiolia as the king in Valuable Artwork.
            // Keep the story actor and both quest links. The Official is a separate NPC.
            if (place == "Athens" && name == NameOf("IDName00005391") &&
                _npcs.FirstOrDefault(n => n.Scene == 1024001 && n.Role == "story" && n.Name == "King of Athens") is { } king &&
                row.Text("coordinates").Split(',') is [var east, var north] &&
                float.TryParse(east, CultureInfo.InvariantCulture, out float x) &&
                float.TryParse(north, CultureInfo.InvariantCulture, out float z))
            {
                king.Name = $"{name}, King of Athens";
                // the guide's map point (66.4, -60.1) is on the top steps' edge, where he stood with his feet in the stair (REP-01,
                // Soldier96 2026-12-18; still clipping in rc9). The palace steps run diagonally (top edge x - z = 126.5 on the walk
                // grid) and go down to the north-west: he stands 2.5 m back on the flat landing at 25.1 m, between the two
                // blocked cells of the landing, and faces straight down the steps (315 degrees, toward the approach) [estimate]
                _leaderPositions.Add((king, x + 1.4f, z - 2.2f, 3150));
                king.Greeting = $"Welcome, captain. I am {name}, King of Athens. What brings you to my court?";
                king.Source = "0.70 task.ini 5180250 and IDName00005391, VCWiki Athens NPC 4 [high]; position: Zephyrus city leaders 2008-02-17, verified on the Athens steps [medium]; model and facing [estimate]";
                EnApplied("traders");
                continue;
            }
            bool found = _npcs.Any(n => Norm(n.Name) == Norm(name) && (place == null || PlaceOfScene(n.Scene) == place));
            if (found) EnConfirmed("traders");
            else absent.Add($"{name} ({row.Text("port")} {row.Text("coordinates")})");
        }
        if (absent.Count > 0) EnNote("traders", $"{absent.Count} city leaders of the 2008 'Empires, Cities, Leaders' guide have no NPC of that name in their port (our officials are generic): {string.Join("; ", absent)}");
    }

    // ----------------------------------------------------------------- quests

    private sealed record EnReward(int? Silver, int? Experience, string? Skill, SortedDictionary<string, int> Extra, int? Reputation, bool Multi);

    private static EnReward EnQuestReward(ResearchRow row)
    {
        string silverText = row.Text("silver"), expText = row.Text("experience"), repText = row.Text("reputation");
        bool multi = silverText.Contains('+') || repText.Contains('+') || expText.Contains("1st", StringComparison.Ordinal);
        var extra = new SortedDictionary<string, int>(StringComparer.Ordinal);
        string? skill = null;
        int? exp = null;
        foreach (Match m in Regex.Matches(expText, @"(SKILL_[A-Z_]+)\s+(\d+)"))
        {
            int v = int.Parse(m.Groups[2].Value);
            if (skill == null) { skill = m.Groups[1].Value; exp = v; }
            else extra[m.Groups[1].Value] = v;
        }
        if (skill == null && Whole(expText) is int plain) exp = plain;
        return new EnReward(multi ? null : Whole(silverText), exp, skill, extra, multi ? null : Whole(repText), multi);
    }

    private static string EnShow(QuestOut q)
        => $"silver {q.Gold}, EXP {q.Experience} {q.Skill}{(q.SkillRewards is { Count: > 0 } s ? ", " + string.Join(", ", s.Select(x => $"{x.Key} +{x.Value}")) : "")}, reputation {q.Reputation}";

    /// <summary>
    /// quests_found_en (Zephyrus "12 Million Quest", 2008-04-04, the English walkthrough of the Venice / Crete / Kiz Kulesi /
    /// Carnival / Galileo / Comprehensive war / Genghis Khan story chains). Rows with a quest id: a guessed step takes the row
    /// (the guide's "one reward at the end" makes the earlier steps pay nothing); a step whose reward the earlier passes merged
    /// from several stages onto a later step is not paid twice (note); a sourced step is compared (confirmed / conflict). Rows
    /// without an id are stages our quests do not split out: notes. A whole reward paid on two steps of a chain is reported.
    /// </summary>
    private void EnQuests(List<ResearchRow> rows)
    {
        var chains = new HashSet<int>();
        foreach (ResearchRow row in rows)
        {
            string name = row.Text("quest_name");
            if (!int.TryParse(row.Text("quest_id"), out int id) || _quests.FirstOrDefault(q => q.Id == id) is not { } quest)
            {
                string catalogue = Regex.IsMatch(name, "Kiz Kulesi") ? " (catalogue ids 5370001/5370002: no server quest of that chain)" : "";
                EnNote("quests", $"'{name}': a stage our quests do not split out{catalogue}: silver {row.Text("silver")}, EXP {row.Text("experience")}, reputation {row.Text("reputation")} ({EnCite(row)})");
                continue;
            }
            chains.Add(V4Chain(id));
            EnReward r = EnQuestReward(row);
            bool guessed = RefitGuessed.IsMatch(quest.Source) && ExistingRewardTag(quest.Source) == null;
            if (r.Multi)
            {
                EnConflict("quests", $"{id} '{quest.Name}': the guide pays this stage in parts (silver {row.Text("silver")}, reputation {row.Text("reputation")}, EXP {row.Text("experience")}) vs ours {EnShow(quest)} ({EnCite(row)}): kept");
                continue;
            }
            if (guessed && EnTrusted(row))
            {
                QuestOut? elsewhere = _quests.FirstOrDefault(q => q.Id != id && V4Chain(q.Id) == V4Chain(id) && ExistingRewardTag(q.Source) != null
                    && ((r.Silver is > 0 && q.Gold == r.Silver) || (r.Reputation is > 0 && q.Reputation == r.Reputation)));
                if (elsewhere != null)
                {
                    EnNote("quests", $"{id} '{quest.Name}': the guide's reward (silver {r.Silver}, reputation {r.Reputation}) is already part of {elsewhere.Id} '{elsewhere.Name}' ({EnShow(elsewhere)}, stage rewards merged by an earlier pass): not paid twice");
                    continue;
                }
                string was = EnShow(quest);
                quest.Gold = r.Silver ?? 0;
                quest.Experience = r.Experience ?? 0;
                quest.Skill = quest.Experience == 0 ? null : r.Skill ?? quest.Skill;
                quest.SkillRewards = r.Extra.Count == 0 ? null : r.Extra;
                quest.Reputation = r.Reputation ?? 0;
                string text = $"rewards forums-en ({EnShow(quest)}; was {was}): {EnCite(row)}";
                quest.Source = RefitGuessed.Replace(quest.Source, _ => text, 1);
                EnApplied("quests");
                continue;
            }
            var diffs = new List<string>();
            if (r.Silver is int s && s != quest.Gold) diffs.Add($"silver {s} vs {quest.Gold}");
            if (r.Reputation is int rep && rep != quest.Reputation) diffs.Add($"reputation {rep} vs {quest.Reputation}");
            var want = new SortedDictionary<string, int>(r.Extra, StringComparer.Ordinal);
            if (r.Skill != null && r.Experience is int e) want[r.Skill] = e;
            var ours = new SortedDictionary<string, int>(quest.SkillRewards ?? new SortedDictionary<string, int>(), StringComparer.Ordinal);
            if (quest.Skill != null && quest.Experience > 0) ours[quest.Skill] = quest.Experience;
            if (r.Skill != null || r.Experience is 0)
            {
                foreach (var w in want.Where(w => ours.GetValueOrDefault(w.Key) != w.Value)) diffs.Add($"{w.Key} {w.Value} vs {ours.GetValueOrDefault(w.Key)}");
                foreach (var o in ours.Where(o => !want.ContainsKey(o.Key))) diffs.Add($"ours also pays {o.Key} +{o.Value}");
            }
            if (diffs.Count == 0) EnConfirmed("quests");
            else EnConflict("quests", $"{id} '{quest.Name}': guide {string.Join("; ", diffs)} ({EnCite(row)}): kept the sourced values ({Regex.Match(quest.Source, @"rewards[^:]*").Value})");
        }
        // A whole-quest reward paid on two steps of one chain (a quest-id row on the first step and a stage row on the last).
        foreach (int chain in chains)
        {
            var steps = _quests.Where(q => V4Chain(q.Id) == chain && q.Category == "Story").OrderBy(q => q.Id).ToList();
            foreach (var pair in steps.SelectMany((a, i) => steps.Skip(i + 1).Select(b => (a, b))))
                if (pair.a.Gold > 0 && pair.a.Gold == pair.b.Gold && pair.a.Reputation == pair.b.Reputation && pair.a.Reputation > 0)
                    EnConflict("quests", $"chain {chain}: {pair.a.Id} '{pair.a.Name}' and {pair.b.Id} '{pair.b.Name}' both pay silver {pair.a.Gold} / reputation {pair.a.Reputation}; the guide pays the chain's reward once, at the end: both sourced, kept (check)");
        }
    }

    // ----------------------------------------------------------------- ships

    /// <summary>ships_found_en: the 2008 battleship rebuild table (levels 1-6) and the July 2007 level-10 hull table, compared
    /// with the hand-made ships.json (Rebuilds, Classes); hand-made data wins, differences are listed.</summary>
    private void EnShips(List<ResearchRow> rows)
    {
        JsonElement ships = ReadJson("ships.json");
        foreach (ResearchRow row in rows)
        {
            int tier = Whole(row.Text("tier")) ?? 0;
            if (row.Text("ship").Contains("(rebuild)", StringComparison.Ordinal))
            {
                JsonElement? step = ships.TryGetProperty("Rebuilds", out JsonElement list) ? list.EnumerateArray().Cast<JsonElement?>().FirstOrDefault(s => s!.Value.GetProperty("Tier").GetInt32() == tier) : null;
                if (step == null) { EnNote("ships", $"rebuild level {tier}: not in ships.json"); continue; }
                var diffs = new List<string>();
                int silver = step.Value.GetProperty("Silver").GetInt32(), count = step.Value.GetProperty("Count").GetInt32(), me = step.Value.GetProperty("AttributeLevel").GetInt32();
                if (Whole(row.Text("silver")) is int s && s != silver) diffs.Add($"silver {s} vs {silver}");
                if (Whole(row.Text("timber")) is int c && c != count) diffs.Add($"count {c} vs {count}");
                if (Whole(row.Text("military_equipment")) is int m && m != me && !(m == 0 && me == 1)) diffs.Add($"ME {m} vs {me}");
                var levels = Regex.Matches(row.Text("timber"), @"Level (\d+)").Select(x => int.Parse(x.Groups[1].Value)).ToList();
                var ourLevels = step.Value.GetProperty("Timber").EnumerateArray().Select(x => x.GetInt32()).ToList();
                if (!levels.SequenceEqual(ourLevels)) diffs.Add($"material levels {string.Join("/", levels)} vs {string.Join("/", ourLevels)}");
                var towns = row.Text("towns").Split(';').Select(t => t.Trim()).Where(t => t.Length > 0).ToList();
                var ourTowns = step.Value.GetProperty("Cities").EnumerateArray().Select(x => x.GetString() ?? "").ToList();
                var extraTowns = towns.Where(t => !ourTowns.Contains(t, StringComparer.OrdinalIgnoreCase)).ToList();
                if (extraTowns.Count > 0) EnNote("ships", $"rebuild level {tier}: the 2008 table also names {string.Join(", ", extraTowns)} (ours {string.Join(", ", ourTowns)})");
                if (diffs.Count == 0) EnConfirmed("ships");
                else EnConflict("ships", $"rebuild level {tier}: {string.Join("; ", diffs)} ({EnCite(row)}): hand-made ships.json kept");
                continue;
            }
            int kind = row.Text("kind") switch { "battle" => 0, "trading" => 1, _ => 2 };
            JsonElement? cls = ships.GetProperty("Classes").EnumerateArray().Cast<JsonElement?>().FirstOrDefault(c => c!.Value.GetProperty("Kind").GetInt32() == kind && c.Value.GetProperty("Tier").GetInt32() == tier);
            if (cls == null) { EnNote("ships", $"{row.Text("ship")}: no class of that kind/tier"); continue; }
            var d2 = new List<string>();
            void Cmp(string label, string column, string field)
            {
                if (Whole(row.Text(column)) is int v && cls.Value.TryGetProperty(field, out JsonElement o) && o.GetInt32() != v) d2.Add($"{label} {v} vs {o.GetInt32()}");
            }
            Cmp("cannons", "cannons", "Cannons"); Cmp("hull", "hull", "Hull"); Cmp("sail", "sail", "Sail"); Cmp("sailors", "sailors", "Sailors");
            Cmp("load", "load", "Load"); Cmp("square-sail propulsion", "square_sail", "Triangular"); Cmp("fore-and-aft propulsion", "fore_and_aft_sail", "Square");
            Cmp("turning", "turning", "Turning"); Cmp("voyage", "voyage_skill", "Voyage"); Cmp("second skill", "second_skill", "SecondSkill");
            if (d2.Count == 0) EnConfirmed("ships");
            else EnConflict("ships", $"{row.Text("ship")}: {string.Join("; ", d2)} ({EnCite(row)}): hand-made ships.json kept");
            if (Whole(row.Text("oar")) is > 0) EnNote("ships", $"{row.Text("ship")}: oar propulsion {row.Text("oar")} (ships.json has no oar field); note the 2007 table calls ships.json's Triangular value the square-sail propulsion");
        }
    }

    // ----------------------------------------------------------------- items

    /// <summary>items_found_en: prices and sellers from the 2008 walkthrough (hand-made prices compared; a seller that does
    /// not stock the article is a note: shops are not changed here). Rows without a key are listed.</summary>
    private void EnItems(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows)
        {
            string key = row.Text("item_key"), name = row.Text("english_name");
            if (key.Length == 0 || !KnownItem(key)) { EnNote("items", $"{name}: {row.Text("price")} {row.Text("obtained_from")} {row.Text("use_or_contents")} ({EnCite(row)})".Trim()); continue; }
            int? price = Whole(row.Text("price"));
            int? ours = _handGoods.TryGetProperty(key, out JsonElement hand) && hand.TryGetProperty("Price", out JsonElement hp) ? hp.GetInt32()
                : _goods.TryGetValue(key, out GoodsOut? g) ? g.Price : null;
            if (price is int p)
            {
                if (ours == p) EnConfirmed("items");
                else if (ours == null) EnNote("items", $"{name} ({key}): no server price; the 2008 guide pays {p:N0} ({EnCite(row)})");
                else EnConflict("items", $"{name} ({key}): guide price {p:N0} vs ours {ours:N0} ({EnCite(row)}): kept");
            }
            string seller = row.Text("obtained_from");
            Match where = Regex.Match(seller, @"^(\w+)\s+(Blacksmith|\(shipyard\))");
            if (where.Success && EnPlace(where.Groups[1].Value) is { } place)
            {
                string[] roles = where.Groups[2].Value == "Blacksmith" ? new[] { "Blacksmith", "Weapon Store" } : new[] { "Shipyard Boss" };
                bool stocked = _npcs.Any(n => roles.Contains(n.Role) && PlaceOfScene(n.Scene) == place && n.Shop?.Values.Any(l => l.Contains(key)) == true);
                if (stocked) EnConfirmed("items");
                else EnNote("items", $"{name} ({key}): the guide buys it from the {seller}; no {string.Join("/", roles)} of {place} stocks it (gap, not added)");
            }
        }
    }

    // ----------------------------------------------------------------- rules

    /// <summary>rules_found_en: the skill curve, stunt points, stunt levels and the clock are checked against rules.json; the
    /// rest is listed with its era (research070.json ForumsEn.Rules).</summary>
    private void EnRules(List<ResearchRow> rows)
    {
        JsonElement rules = ReadJson("rules.json");
        JsonElement skills = rules.GetProperty("Skills");
        int Int(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) ? v.GetInt32() : -1;
        foreach (ResearchRow row in rows)
        {
            string topic = row.Text("topic"), rule = row.Text("rule");
            string verdict = "listed";
            if (topic == "skills" && rule.StartsWith("experience to reach level", StringComparison.Ordinal))
                verdict = Int(skills, "ExperienceFactor") == 50 ? "confirmed: rules.json Skills.ExperienceFactor 50 (ExperienceToNext = 50*(L+1)^3)" : $"conflict: ExperienceFactor {Int(skills, "ExperienceFactor")}";
            else if (topic == "skills" && rule == "stunt points")
                verdict = Int(skills, "StuntPointsAtLearning") == 1 && Int(skills, "LevelsPerStuntPoint") == 4 ? "confirmed: StuntPointsAtLearning 1, LevelsPerStuntPoint 4" : "conflict: stunt point rules differ";
            else if (topic == "skills" && rule.StartsWith("stunt (ability) level", StringComparison.Ordinal))
                verdict = Int(skills, "StuntLevelStep") == 6 && Int(skills, "StuntLevelOffset") == 5 && Int(skills, "StuntLevelMax") == 10 ? "confirmed: StuntLevelStep 6, StuntLevelOffset 5, StuntLevelMax 10" : "conflict: stunt level rules differ";
            else if (topic == "skills" && rule.StartsWith("skill tutor stunt cap", StringComparison.Ordinal))
                verdict = "per port: see tutors";
            else if (topic == "clock")
                verdict = Int(rules.GetProperty("Clock"), "HourSeconds") == 60 ? "confirmed: Clock.HourSeconds 60 (months: the server counts 30-day months, the guide 28-31)" : "conflict: Clock.HourSeconds differs";
            else if (topic == "skills" && rule.StartsWith("skills that can be mastered", StringComparison.Ordinal))
                verdict = $"note: rules.json PromotedSkillLimit {Int(skills, "PromotedSkillLimit")}, PhaseOneCap {Int(skills, "PhaseOneCap")} (Jan 2007 post, before 0.70)";
            else if (topic == "ships" && rule.StartsWith("battleship rebuild", StringComparison.Ordinal))
                verdict = "per level: see ships";
            else if (topic == "treasure")
                verdict = "see treasure";
            if (!EnTrusted(row)) verdict = "later era: " + verdict;
            if (verdict.StartsWith("confirmed", StringComparison.Ordinal)) EnConfirmed("rules");
            else if (verdict.StartsWith("conflict", StringComparison.Ordinal)) EnConflict("rules", $"{topic}: {rule}: {verdict} ({EnCite(row)})");
            _enRules.Add(new { Topic = topic, Rule = rule, Value = row.Text("value"), Unit = row.Text("unit"), Verdict = verdict, Posted = row.Text("post_date"), Author = row.Text("author"), Source = Cite(row) });
        }
    }

    // ----------------------------------------------------------------- treasure guide

    /// <summary>The Zephyrus "TREASURES GUIDE" (mark03, Sun Feb 17, 2008 10:30 pm) is the post saved as
    /// research-070/treasure-guide-2008 (applied by its own step): the date line and the assembly cost line are compared;
    /// the June 2009 mmorpg.com costs are listed.</summary>
    private void EnTreasure(List<ResearchRow> rules)
    {
        string folder = Path.Combine(_gameFolder, "research-070", "treasure-guide-2008");
        // the guide's assembly costs as a fact table (pieces, cost, posted, source): "6 pieces: 54k", ...
        string costs070 = Path.Combine(folder, "treasures_guide_2008-02-17_costs.csv");
        string? text = File.Exists(costs070)
            ? string.Join("\n", ResearchWorld070Tables.ReadCsv(File.ReadAllText(costs070, Encoding.UTF8).TrimStart('\uFEFF')).Skip(1)
                .Where(r => r.Count >= 4).Select(r => $"{r[0]} pieces: {r[1]} | {r[3]}"))
            : null;
        if (text == null) { EnNote("treasure", "research-070/treasure-guide-2008 missing: not compared"); return; }
        if (text.Contains("Sun Feb 17, 2008 10:30 pm", StringComparison.Ordinal)) EnNote("treasure", "treasure-guide-2008 is the Zephyrus post t32 'TREASURES GUIDE' by mark03, Sun Feb 17, 2008 10:30 pm (https://zephyrus.forumotion.com/t32-treasures-guide): provenance");
        foreach (ResearchRow row in rules.Where(r => r.Text("topic") == "treasure"))
        {
            var costs = Regex.Matches(row.Text("value"), @"(\d+) pieces (?:lvl1 )?([\d,]+k)").Select(m => $"{m.Groups[1].Value} pieces: {m.Groups[2].Value.Replace(",", "")}").ToList();
            if (costs.Count > 0)
            {
                var missing = costs.Where(c => !text.Contains(c, StringComparison.Ordinal)).ToList();
                if (missing.Count == 0) EnConfirmed("treasure");
                else EnConflict("treasure", $"assembly costs {string.Join(", ", missing)} not in the treasure-guide-2008 text ({EnCite(row)})");
            }
            else EnNote("treasure", $"{row.Text("rule")}: {row.Text("value")} ({EnCite(row)}; the 2008 guide: 50 pieces 3,750k, 60 pieces 5,400k)");
        }
    }

    // ----------------------------------------------------------------- monsters and drops

    /// <summary>monsters_found_en / drops_found_en: no stats or chances, only names and places: matched to our spawns (notes).</summary>
    private void EnCreatures(List<ResearchRow> monsters, List<ResearchRow> drops)
    {
        foreach (ResearchRow row in monsters)
        {
            List<MonsterOut> spawns = SpawnsNamed(row.Text("monster_name"));
            EnNote("monsters", $"{row.Text("monster_name")} ({row.Text("area")}): {(spawns.Count == 0 ? "no spawn of that name" : $"{spawns.Count} spawn(s), level {spawns[0].Level}, HP {spawns[0].Hp}")}; {row.Text("notes")} ({EnCite(row)})");
        }
        foreach (ResearchRow row in drops)
        {
            string monster = row.Text("monster_name");
            List<MonsterOut> spawns = SpawnsNamed(monster);
            EnNote("drops", $"{monster} -> {row.Text("item_name_or_key")}: {(spawns.Count == 0 ? "no spawn of that name" : $"{spawns.Count} spawn(s)")}, no chance given: listed ({EnCite(row)})");
        }
    }
}
