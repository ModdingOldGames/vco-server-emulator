using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// The 0.70 world research (data/game/research-070/*_found.csv, report RESEARCH_REPORT_WORLD_070.md, prompt
/// RESEARCH_PROMPT_WORLD_070.md): quests, monsters, drops, recipes, gathering, NPCs, discoveries, ships and rules found in
/// period sources for the records whose values were guessed (missing_*_070.csv). Every row ends with source_url,
/// source_date_or_version, confidence (high/medium/low) and notes; rows load as <see cref="ResearchRow"/>s of the tables
/// "quests_found", "monsters_found", ... so <see cref="ResearchRow.Cite"/> works as for the other research tables.
/// </summary>
public sealed class ResearchWorld070Tables
{
    public ResearchWorld070Tables(string folder)
    {
        Folder = folder;
        Quests = Rows("quests_found");
        Monsters = Rows("monsters_found");
        Drops = Rows("drops_found");
        Recipes = Rows("recipes_found");
        Gathering = Rows("gathering_found");
        Npcs = Rows("npcs_found");
        Discoveries = Rows("discoveries_found");
        Ships = Rows("ships_found");
        Rules = Rows("rules_found");
    }

    public string Folder { get; }
    public bool Present => Quests.Count > 0 || Monsters.Count > 0 || Discoveries.Count > 0;
    public List<ResearchRow> Quests { get; }
    public List<ResearchRow> Monsters { get; }
    public List<ResearchRow> Drops { get; }
    public List<ResearchRow> Recipes { get; }
    public List<ResearchRow> Gathering { get; }
    public List<ResearchRow> Npcs { get; }
    public List<ResearchRow> Discoveries { get; }
    public List<ResearchRow> Ships { get; }
    public List<ResearchRow> Rules { get; }

    private List<ResearchRow> Rows(string table)
    {
        string path = Path.Combine(Folder, table + ".csv");
        var rows = new List<ResearchRow>();
        if (!File.Exists(path)) return rows;
        List<List<string>> cells = ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿'));
        if (cells.Count == 0) return rows;
        // "confidence(high|medium|low)" -> "confidence"; "items(key or name x amount; ...)" -> "items" (the text before "(").
        List<string> header = cells[0].Select(h => Regex.Replace(h.Trim(), @"\(.*$", "")).ToList();
        for (int i = 1; i < cells.Count; i++)
        {
            if (cells[i].Count < 2) continue;
            var row = new SortedDictionary<string, string>(StringComparer.Ordinal);
            for (int c = 0; c < header.Count; c++) row[header[c]] = c < cells[i].Count ? cells[i][c] : "";
            rows.Add(new ResearchRow(table, rows.Count, JsonSerializer.SerializeToElement(row)));
        }
        return rows;
    }

    /// <summary>RFC 4180 CSV: quoted fields may hold commas, doubled quotes and line breaks.</summary>
    public static List<List<string>> ReadCsv(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else field.Append(c);
                continue;
            }
            switch (c)
            {
                case '"': quoted = true; break;
                case ',': row.Add(HiddenCells.Reveal(field.ToString())); field.Clear(); break;
                case '\r': break;
                case '\n': row.Add(HiddenCells.Reveal(field.ToString())); field.Clear(); rows.Add(row); row = new List<string>(); break;
                default: field.Append(c); break;
            }
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(HiddenCells.Reveal(field.ToString())); rows.Add(row); }
        return rows;
    }
}

/// <summary>
/// Applies the 0.70 world research (ResearchWorld070Tables) where it beats the generator's guesses: quest rewards, monster
/// stats, drop lists, the crafting success rule, fishing and mining/lumber yields per place, NPC spots and trader stock,
/// discovery spots, shipyard lists. Records are matched by key or id first, then by name plus place; a value tagged [high]
/// from the client is never replaced. Each changed record's Source cites the research row (url, version) [confidence];
/// unmatched rows and conflicts are listed in summary.json notes and research070.json World. docs/content-sources.md
/// "0.70 world research".
/// </summary>
public sealed partial class Generator
{
    private ResearchWorld070Tables? _world;
    private readonly SortedDictionary<string, int> _worldUpdated = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _worldConfirmed = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _worldUnmatched = new(StringComparer.Ordinal);
    private readonly List<string> _worldConflicts = new();
    private readonly List<object> _worldRules = new();
    private object? _recipeRules;

    private ResearchWorld070Tables? World070()
    {
        if (_world != null) return _world.Present ? _world : null;
        _world = new ResearchWorld070Tables(Path.Combine(_gameFolder, "research-070"));
        if (!_world.Present) _notes.Add("0.70 world research (research-070/*_found.csv) missing: not applied");
        return _world.Present ? _world : null;
    }

    private void Updated(string domain, int n = 1) => _worldUpdated[domain] = _worldUpdated.GetValueOrDefault(domain) + n;
    private void Confirmed(string domain, int n = 1) => _worldConfirmed[domain] = _worldConfirmed.GetValueOrDefault(domain) + n;

    private void Unmatched(string domain, ResearchRow row, string what)
    {
        if (!_worldUnmatched.TryGetValue(domain, out List<string>? list)) _worldUnmatched[domain] = list = new List<string>();
        list.Add($"#{row.Index} {what}");
    }

    /// <summary>"[high]" for a research row (its confidence), for Source strings.</summary>
    private static string Tag(ResearchRow row) => "[" + row.Confidence + "]";

    /// <summary>The research URL and version without the table prefix (shorter Source notes).</summary>
    private static string Cite(ResearchRow row) => row.Cite();

    private static int? Whole(string text)
    {
        Match m = Regex.Match(text.Replace(",", "").Replace(" ", ""), @"^-?\d+");
        return m.Success && long.TryParse(m.Value, out long v) && v <= int.MaxValue && v >= int.MinValue ? (int)v : null;
    }

    // ================================================================= early: trader stock (before BuildNpcs)

    /// <summary>17173 city table (npcs_found Trader rows): the six goods of each port's exchange, by Chinese name. Applied
    /// where the server's list came from the fandom wiki [low-medium]; the GameFAQs lists [medium] are compared only.</summary>
    private void ApplyWorld070TraderGoods()
    {
        if (World070() is not { } w) return;
        foreach (ResearchRow row in w.Npcs.Where(r => r.Text("role") == "Trader"))
        {
            string cnCity = row.Text("port");
            string? place = ChineseCities.TryGetValue(cnCity, out string? en) ? en : cnCity == "马斯咯特" ? "Muscat" : null;
            place = place == null ? null : FindPlace(place);
            if (place == null) { Unmatched("npcs", row, $"trader of {cnCity}: no such port"); continue; }
            var keys = new List<string>();
            var missing = new List<string>();
            foreach (string part in row.Text("shop_items").Split('、'))
            {
                string name = Regex.Replace(part, @"\s*\d+\s*级\s*$", "").Trim();
                if (name.Length == 0) continue;
                string? key = KeyOfChinese(name);
                if (key != null && _bales.Values.Any(b => b.Key == key)) { if (!keys.Contains(key)) keys.Add(key); }
                else missing.Add(name);
            }
            if (!_traderGoods.TryGetValue(place, out var old))
            {
                Unmatched("npcs", row, $"trader of {place}: the server has no trader stock there");
                continue;
            }
            bool same = old.Keys.Count == keys.Count && old.Keys.All(keys.Contains);
            if (same) { Confirmed("npcs"); _traderGoods[place] = (old.Keys, old.Source + $"; same six goods: {Cite(row)}"); continue; }
            if (missing.Count > 0 || keys.Count < 4)
            {
                _worldConflicts.Add($"trader {place}: research goods {row.Text("shop_items")} ({Cite(row)}) not all known ({string.Join(", ", missing)}): kept {old.Source}");
                continue;
            }
            if (old.Source.Contains("[medium]", StringComparison.Ordinal) || old.Source.Contains("[high]", StringComparison.Ordinal))
            {
                _worldConflicts.Add($"trader {place}: research {row.Text("shop_items")} ({Cite(row)}) differs from {old.Source}: kept the English 2007 list");
                continue;
            }
            _traderGoods[place] = (keys, $"17173 city table '{row.Text("shop_items")}': {Cite(row)} (was {old.Source})");
            Updated("npcs");
        }
    }

    // ================================================================= early: shipyards (inside BuildShipyards)

    /// <summary>ships_found tier rows (fandom "Ship"): the ports whose shipyards sell each tier band. Added to the hulls'
    /// ports (the fandom rebuild ports stay); the per-hull rows only confirm (client shipinfo.ini stats win).</summary>
    private void ApplyWorld070Ships()
    {
        if (World070() is not { } w) return;
        foreach (ResearchRow row in w.Ships)
        {
            string tier = row.Text("tier");
            Match band = Regex.Match(tier, @"^T?(\d+)(?:-(\d+))?$");
            if (row.Text("shipyards").Length == 0)
            {
                // A single hull: matched by English (fandom) or Chinese (17173 class table) name for the record only.
                string name = Regex.Replace(row.Text("hull_name"), @"\s*\(.*$", "").Trim();
                ShipOut? ship = _shipTypes.FirstOrDefault(s => Norm(NameOf(s.Name)) == Norm(name) || Norm(s.Label) == Norm(name));
                if (ship != null && band.Success && int.Parse(band.Groups[1].Value) == ship.Tier) Confirmed("ships");
                else if (ship != null) _worldConflicts.Add($"ship {name}: research tier {tier} vs server tier {ship.Tier} ({Cite(row)})");
                else Unmatched("ships", row, $"{row.Text("hull_name")} (no hull of that name; 17173 class rows describe the 2005-2008 generic hulls)");
                continue;
            }
            if (!band.Success) { Unmatched("ships", row, $"tier '{tier}' not parsed"); continue; }
            int from = int.Parse(band.Groups[1].Value), to = band.Groups[2].Success ? int.Parse(band.Groups[2].Value) : from;
            if (from <= 1)
            {
                // "T1 starter/birth ports; T2 Genoa/mediterranean shipyards": one port list for two tiers, not split.
                Unmatched("ships", row, $"{tier} ports '{row.Text("shipyards")}' name birth ports and tier-2 yards together: not applied");
                continue;
            }
            var ports = new List<string>();
            foreach (string raw in row.Text("shipyards").Split(';'))
                if (FindPlace(raw.Trim()) is { } place && !ports.Contains(place)) ports.Add(place);
                else if (FindPlace(raw.Trim()) == null) _worldConflicts.Add($"ships {tier}: port '{raw.Trim()}' unknown ({Cite(row)})");
            int changed = 0;
            foreach (ShipOut ship in _shipTypes.Where(s => s.Tier >= from && s.Tier <= to && s.Tier <= 10))
            {
                var added = ports.Where(p => !ship.Ports.Contains(p)).ToList();
                if (added.Count == 0) { Confirmed("ships"); continue; }
                ship.Ports.AddRange(added);
                ship.Source += $"; also sold at {string.Join(", ", added)}: {Cite(row)} tier band {tier}";
                changed++;
            }
            if (changed > 0) Updated("ships", changed);
        }
    }

    // ================================================================= late: everything else (before AuditQuestBoard070)

    private void ApplyWorld070()
    {
        if (World070() is not { } w) return;
        ApplyWorld070Monsters(w);
        ApplyWorld070Drops(w);
        ApplyWorld070Recipes(w);
        ApplyWorld070Gathering(w);
        ApplyWorld070Npcs(w);
        ApplyWorld070Discoveries(w);
        ApplyWorld070Quests(w);
        ApplyWorld070Rules(w);
        foreach (string domain in new[] { "quests", "monsters", "drops", "recipes", "gathering", "npcs", "discoveries", "ships", "rules" })
        {
            List<string> un = _worldUnmatched.GetValueOrDefault(domain) ?? new List<string>();
            _notes.Add($"0.70 world research {domain}: {_worldUpdated.GetValueOrDefault(domain)} record(s) updated, {_worldConfirmed.GetValueOrDefault(domain)} confirmed, {un.Count} row(s) unmatched"
                + (un.Count > 0 ? " (e.g. " + string.Join("; ", un.Take(4)) + ")" : ""));
        }
        _notes.Add($"0.70 world research: {_worldConflicts.Count} conflict(s) kept as notes (research070.json World.Conflicts)");
    }

    private object WorldReport() => new
    {
        Tables = _world == null ? new Dictionary<string, int>() : new Dictionary<string, int>
        {
            ["quests_found"] = _world.Quests.Count, ["monsters_found"] = _world.Monsters.Count, ["drops_found"] = _world.Drops.Count,
            ["recipes_found"] = _world.Recipes.Count, ["gathering_found"] = _world.Gathering.Count, ["npcs_found"] = _world.Npcs.Count,
            ["discoveries_found"] = _world.Discoveries.Count, ["ships_found"] = _world.Ships.Count, ["rules_found"] = _world.Rules.Count,
        },
        Updated = _worldUpdated,
        Confirmed = _worldConfirmed,
        Unmatched = _worldUnmatched,
        Conflicts = _worldConflicts,
        Rules = _worldRules,
    };

    // ----------------------------------------------------------------- monsters

    private static bool AreaFits(string area, int scene)
    {
        if (area.Length == 0) return true;
        if (int.TryParse(area, out int id)) return id == scene;
        if (area.Contains("Hurricane", StringComparison.OrdinalIgnoreCase)) return scene / 100 == 16010;
        if (area.Contains("Mayan", StringComparison.OrdinalIgnoreCase)) return scene / 100 == 16021;
        return true;
    }

    private List<MonsterOut> SpawnsNamed(string name)
    {
        string n = Norm(Regex.Replace(name, @"\s*\((?:Athens|Alexander|Mayan mob)\)", ""));
        string alt = Norm(Regex.Replace(name, @"[()]", " "));
        return _monsters.Where(m => Norm(m.Name) == n || Norm(m.Name) == alt).ToList();
    }

    private void ApplyWorld070Monsters(ResearchWorld070Tables w)
    {
        foreach (ResearchRow row in w.Monsters)
        {
            string name = row.Text("monster_name"), area = row.Text("area");
            if (name.Length == 0 || Regex.IsMatch(name, @"^\d+$")) { Unmatched("monsters", row, $"'{name}' (no monster name in the row)"); continue; }
            List<MonsterOut> spawns;
            if (row.Int("monster_id") is int id && _monsters.FirstOrDefault(m => m.Id == id) is { } byId && Norm(byId.Name) == Norm(name))
            {
                if (!AreaFits(area, byId.Scene)) { Unmatched("monsters", row, $"{name}: id {id} is in scene {byId.Scene}, research area '{area}'"); continue; }
                spawns = _monsters.Where(m => m.Name == byId.Name && m.Scene == byId.Scene).ToList();
            }
            else
            {
                spawns = SpawnsNamed(name).Where(m => AreaFits(area, m.Scene)).ToList();
                if (spawns.Count == 0 && name.Any(c => c > 0x7e)) spawns = KeyOfChinese(name) is { } key && NameOf(key) is { } en ? SpawnsNamed(en) : spawns;
            }
            if (spawns.Count == 0) { Unmatched("monsters", row, $"{name} ({area})"); continue; }
            var changes = new List<string>();
            int? Value(string column) => Whole(row.Text(column));
            // A stat 5x away from the server's is a parse slip of the row (Queen Bee "defence 110" = its hit): kept as a conflict.
            bool Sane(int research, int ours) => ours <= 0 || research <= 0 || (research <= ours * 5 && research * 5 >= ours);
            foreach (MonsterOut m in spawns)
            {
                var here = new List<string>();
                void Set(string label, int? research, int ours, Action<int> apply, bool checkSane = true)
                {
                    if (research is not int v || v == ours) return;
                    if (checkSane && !Sane(v, ours)) { if (m == spawns[0]) _worldConflicts.Add($"monster {m.Name}: research {label} {v} vs {ours} ({Cite(row)}): kept"); return; }
                    apply(v);
                    here.Add($"{label} {ours}->{v}");
                }
                // The 17173 npc.htm rows (Chinese names) carry the region band 0-10 in "level", not the monster level.
                if (!name.Any(ch => ch > 0x7e) && row.Text("level") is { } lv && Regex.IsMatch(lv, @"^\d+$")) Set("level", int.Parse(lv), m.Level, v => m.Level = v, false);
                Set("HP", Value("hp"), m.Hp, v => m.Hp = v, false);
                Set("attack", Value("attack"), m.Attack, v => m.Attack = v);
                Set("defence", Value("defence"), m.Defence, v => m.Defence = v);
                Set("hit", Value("hit"), m.Hit, v => m.Hit = v);
                Set("dodge", Value("dodge"), m.Dodge, v => m.Dodge = v);
                Set("kill EXP", Value("kill_exp"), m.KillExp ?? 0, v => m.KillExp = v, false);
                Set("silver", Value("silver_min"), m.Gold, v => m.Gold = v, false);
                if (Value("silver_max") is int max && max != (m.GoldMax ?? m.Gold)) { here.Add($"silver max {m.GoldMax}->{max}"); m.GoldMax = max; }
                if (Value("respawn_seconds") is int respawn && respawn != (m.RespawnSeconds ?? 0)) { here.Add($"respawn {m.RespawnSeconds}->{respawn}"); m.RespawnSeconds = respawn; }
                if (here.Count == 0) continue;
                m.Source += $"; {string.Join(", ", here)}: {Cite(row)}";
                if (changes.Count == 0) changes.AddRange(here);
            }
            if (changes.Count > 0) Updated("monsters", spawns.Count);
            else Confirmed("monsters");
        }
    }

    // ----------------------------------------------------------------- drops

    /// <summary>Research drop names the namelist spells differently.</summary>
    private static readonly Dictionary<string, string> DropAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Spines"] = "Spine", ["Boar Tusks"] = "Wild Boar Tusk", ["Giant Toad Legs"] = "Huge frog leg", ["Toad Legs"] = "Toad leg",
        ["Poisonous Toad Legs"] = "Poisonous frog leg", ["Gobbling Frog Legs"] = "Phagocytosis frog leg", ["Phagocytorsis Frog Leg"] = "Phagocytosis frog leg",
        ["Aberration Poisonous Frog Legs"] = "Aberrance poisonous frog leg", ["Anubis Head"] = "Anubis's Head", ["Pyramid Key"] = "Key of the Pyramid",
        ["Bewitch Mummy Bandages"] = "Bewitch Mummy Bandage", ["Giant Arm Mummy Bandages"] = "Giant Arm Mummy Bandage", ["Dry Mummy Bandages"] = "Dry Mummy Bandage",
        ["Stinky Mummy Bandages"] = "Stinky Mummy Bandage", ["Level 1 Leather"] = "Level1 Leather", ["Level 2 Leather"] = "Level2 Leather",
        ["Level 3 Leather"] = "Level3 Leather", ["Level 4 Leather"] = "Level4 Leather", ["Level 8 Leather"] = "Level8 Leather",
        ["Heart of Cliff Valley Guardian"] = "Guardian's Heart", ["Rare Young Pilose Antler"] = "Rare young pilose antler",
    };

    /// <summary>A research item name or "KEY (name)" as an item key: the key itself, else the namelist name (aliases, plurals).</summary>
    private string? ResearchItemKey(string raw)
    {
        string text = raw.Trim();
        Match keyed = Regex.Match(text, @"^([A-Za-z_]+\d{3,})\b");
        if (keyed.Success && _client.Name(keyed.Groups[1].Value) != null) return keyed.Groups[1].Value;
        if (keyed.Success && _client.Name("IDName_" + keyed.Groups[1].Value) != null) return "IDName_" + keyed.Groups[1].Value;
        string name = DropAliases.GetValueOrDefault(text, text);
        _discoveryKeys ??= _discoveries.Select(d => d.Key).ToHashSet(StringComparer.Ordinal);
        if (_client.Names.Where(p => p.Value.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(p => p.Key)
                .OrderBy(k => KnownItem(k) ? 0 : 1).ThenBy(k => _discoveryKeys.Contains(k) ? 1 : 0).ThenBy(k => k, StringComparer.Ordinal).FirstOrDefault() is { } exact)
            return exact;
        return KeyOf(name);
    }

    private HashSet<string>? _discoveryKeys;

    private void ApplyWorld070Drops(ResearchWorld070Tables w)
    {
        foreach (var group in w.Drops.GroupBy(r => r.Text("monster_name")))
        {
            string monster = group.Key;
            List<MonsterOut> spawns = SpawnsNamed(monster);
            if (spawns.Count == 0)
            {
                foreach (ResearchRow row in group) Unmatched("drops", row, $"{monster}: {row.Text("item_key_or_name")} (no such monster)");
                continue;
            }
            bool boss = spawns.Any(s => s.Tier == 2 || s.Boss != null);
            var listed = new List<(string Key, ResearchRow Row)>();
            var notes = new List<string>();
            foreach (ResearchRow row in group)
            {
                string item = row.Text("item_key_or_name");
                if (Regex.IsMatch(item, @"coins?$", RegexOptions.IgnoreCase)) continue; // silver: the monster's Gold
                if (ResearchItemKey(item) is not { } key)
                {
                    notes.Add($"'{item}' not in the namelist");
                    Unmatched("drops", row, $"{monster}: '{item}' (no item of that name)");
                    continue;
                }
                bool equipment = EquipmentWords.IsMatch(NameOf(key)) && !Regex.IsMatch(NameOf(key), "(fang|tooth|teeth|claw|horn|tusk)$", RegexOptions.IgnoreCase);
                if (!KnownItem(key) && equipment)
                {
                    notes.Add($"'{item}' ({key}) is equipment the server does not know");
                    Unmatched("drops", row, $"{monster}: '{item}' ({key}) unknown equipment");
                    continue;
                }
                if (!KnownItem(key)) EnsureItem(key, 190101, 15 + 12 * Math.Max(0, spawns[0].Level / 10), "Material", 11, Math.Max(1, spawns[0].Level / 20 + 1),
                    $"monster drop ({Cite(row)}); photo of Hide [low]; price 15+12*L [low]");
                if (!listed.Any(l => l.Key == key)) listed.Add((key, row));
            }
            ResearchRow first = group.First();
            // Tables the spawns use now: own (research:/boss), else the model keyword table, else the level tier table.
            var tables = spawns.Select(s => s.Loot ?? (_lootByModel.TryGetValue(s.Model, out string? t) ? t : null)).Distinct().ToList();
            if (listed.Count == 0)
            {
                // Coins only: a monster that falls back to a guessed table (keyword or tier) gets an empty own table.
                if (tables.All(t => t == null || t.StartsWith("model", StringComparison.Ordinal)))
                {
                    string own = "research:" + spawns[0].Name;
                    _lootTables[own] = new List<LootOut>();
                    foreach (MonsterOut s in spawns) { s.Loot = own; s.Source += $"; drops: silver only ({Cite(first)}), the guessed {(tables.FirstOrDefault() ?? "level tier")} table no longer applies"; }
                    Updated("drops");
                }
                else Confirmed("drops");
                continue;
            }
            foreach (string? table in tables)
            {
                if (table == null || table.StartsWith("model", StringComparison.Ordinal))
                {
                    // Guessed keyword or tier loot: the research list replaces it (chances [low] as BuildResearchLoot).
                    string own = "research:" + spawns[0].Name;
                    var drops = new List<LootOut>();
                    foreach ((string key, _) in listed)
                        drops.Add(new LootOut { Item = key, ChancePercent = WorldChance(key, drops.Count, boss) });
                    _lootTables[own] = drops;
                    foreach (MonsterOut s in spawns.Where(s => (s.Loot ?? (_lootByModel.TryGetValue(s.Model, out string? t) ? t : null)) == table))
                    {
                        s.Loot = own;
                        s.Source += $"; drops {string.Join(", ", listed.Select(l => NameOf(l.Key)))}: {Cite(first)} (chances [low]); was {(table ?? "the level tier table")} [low]";
                    }
                    Updated("drops");
                    continue;
                }
                if (!_lootTables.TryGetValue(table, out List<LootOut>? list)) { _lootTables[table] = list = new List<LootOut>(); }
                var added = new List<string>();
                foreach ((string key, ResearchRow row) in listed)
                {
                    if (list.Any(d => d.Item == key)) continue;
                    int chance = Whole(row.Text("chance_percent")) ?? WorldChance(key, list.Count, boss);
                    list.Add(new LootOut { Item = key, ChancePercent = chance });
                    added.Add($"{NameOf(key)} {chance}%{(row.Text("chance_percent").Length == 0 ? " [low]" : "")}");
                }
                var unlisted = list.Where(d => listed.All(l => l.Key != d.Item)).Select(d => NameOf(d.Item)).ToList();
                if (unlisted.Count > 0) _worldConflicts.Add($"drops {monster} ({table}): {string.Join(", ", unlisted)} not in the research list ({Cite(first)}): kept (other source)");
                if (added.Count == 0) { Confirmed("drops"); continue; }
                foreach (MonsterOut s in spawns.Where(s => s.Loot == table || (s.Loot == null && _lootByModel.GetValueOrDefault(s.Model) == table)))
                    s.Source += $"; drops added {string.Join(", ", added)}: {Cite(first)}";
                Updated("drops");
            }
        }
    }

    /// <summary>Chance of a research drop without a published rate [low]: the BuildResearchLoot rule.</summary>
    private int WorldChance(string key, int index, bool boss)
    {
        string name = NameOf(key);
        if (Regex.IsMatch(name, @"\b(badge|medal|ring|pendant|charm)\b", RegexOptions.IgnoreCase)) return boss ? 35 : 3;
        if (Regex.IsMatch(name, "^Key of the Pyramid$", RegexOptions.IgnoreCase)) return 50;
        if (EquipmentWords.IsMatch(name) && !Regex.IsMatch(name, "(fang|tooth|teeth|claw|horn|tusk)$", RegexOptions.IgnoreCase)) return boss ? 20 : 8;
        return index == 0 ? 60 : 30;
    }

    // ----------------------------------------------------------------- recipes

    private void ApplyWorld070Recipes(ResearchWorld070Tables w)
    {
        ResearchRow? smelt = w.Rules.FirstOrDefault(r => r.Text("topic") == "Crafting" && r.Text("rule").StartsWith("Smelting", StringComparison.Ordinal));
        ResearchRow? rate = w.Rules.FirstOrDefault(r => r.Text("topic") == "Crafting" && r.Text("rule").Contains("success rate", StringComparison.OrdinalIgnoreCase));
        int basePercent = rate == null ? 70 : Int(Number(rate.Text("value"), @"~?(\d+)%\s*at"), 70);
        int perLevel = rate == null ? 5 : Int(Number(rate.Text("value"), @"\+(\d+)%\s*per level"), 5);
        int cap = rate == null ? 100 : Int(Number(rate.Text("value"), @"caps at\s*(\d+)%"), 100);
        if (rate != null)
            _recipeRules = new { SuccessPerLevelPercent = perLevel, MaxSuccessPercent = cap, Source = $"'{rate.Text("value")}': {Cite(rate)} (post-2010 player guides; was +5%/level to 100% [low])" };
        foreach (RecipeOut recipe in _recipes)
        {
            bool ore = recipe.Category == "SKILL_MINING" && recipe.Ingredients.Count == 1 && _ores.Any(o => o.Key == recipe.Ingredients[0].Name);
            if (ore && smelt != null)
            {
                recipe.SuccessPercent = 0;
                recipe.Source = recipe.Source.Replace("success 70% +5%/level [low]", $"smelting never fails: {Cite(smelt)}");
                Updated("recipes");
            }
            else if (rate != null && recipe.Source.Contains("success 70% +5%/level [low]", StringComparison.Ordinal))
            {
                recipe.SuccessPercent = basePercent;
                recipe.Source = recipe.Source.Replace("success 70% +5%/level [low]", $"success {basePercent}% at the recipe level, +{perLevel}%/level to {cap}%: {Cite(rate)}");
                Updated("recipes");
            }
        }
        // Per-recipe rows: the client's makingitem.ini [high] keeps ingredients and levels; the rows confirm or are noted.
        foreach (ResearchRow row in w.Recipes)
        {
            string product = row.Text("product_key_or_name");
            List<RecipeOut> hits = RecipesFor(product);
            if (hits.Count == 0) { Unmatched("recipes", row, product); continue; }
            int? level = Whole(Regex.Match(row.Text("notes"), @"cols:\s*\D+?(\d+)").Groups[1].Value) ?? Whole(row.Text("skill_level"));
            if (level is int l && hits.All(h => h.SkillLevel != l && h.SkillLevel != l + 3 && h.SkillLevel != l + 6))
                _worldConflicts.Add($"recipe {product}: research skill level {l} vs makingitem.ini {string.Join("/", hits.Select(h => h.SkillLevel))} ({Cite(row)}): client kept");
            else Confirmed("recipes");
        }
    }

    /// <summary>Recipes of a research product: the key, the English or Chinese name, or the three 0.70 variants of a 17173
    /// base weapon (宽刃/轻巧/高级 + name = Broad/Light/High-Level).</summary>
    private List<RecipeOut> RecipesFor(string product)
    {
        var hits = _recipes.Where(r => r.Name == product).ToList();
        if (hits.Count > 0) return hits;
        if (product.Any(c => c > 0x7e))
        {
            if (KeyOfChinese(product) is { } key && _recipes.Where(r => r.Name == key).ToList() is { Count: > 0 } byKey) return byKey;
            var variants = new[] { "宽刃", "轻巧", "高级" }.Select(p => KeyOfChinese(p + product)).Where(k => k != null).ToHashSet();
            return _recipes.Where(r => variants.Contains(r.Name)).ToList();
        }
        string n = Norm(product);
        return _recipes.Where(r => Norm(NameOf(r.Name)) == n || Norm(NameOf(r.Name)) == "male " + n || Norm(NameOf(r.Name)) == "female " + n).ToList();
    }

    // ----------------------------------------------------------------- gathering

    private void ApplyWorld070Gathering(ResearchWorld070Tables w)
    {
        var levelOf = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (key, level) in _ores.Concat(_logs).Concat(_crops).Concat(_fish)) levelOf.TryAdd(key, level);
        var lost = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (ResearchRow row in w.Gathering)
        {
            string skill = row.Text("skill");
            string place = Regex.Replace(row.Text("place"), @"^\*\s*", "");
            if (skill == "SKILL_HALIEUTICS")
            {
                string? port = FindPlace(Regex.Replace(place, @"\s+Offshore$", ""));
                SceneInfo? sea = port == null ? null : OffshoreOf(port);
                NodeOut? node = sea == null ? null : _nodes.FirstOrDefault(n => n.Scene == sea.Id && n.Skill == skill);
                if (node == null) { Unmatched("gathering", row, $"{place}: no fishing ground"); continue; }
                var yields = new List<YieldOut>();
                var skipped = new List<string>();
                foreach (string raw in row.Text("yields").Split(';'))
                {
                    string part = raw.Trim();
                    if (part.Length == 0) continue;
                    Match lv = Regex.Match(part, @"\((\d+)\)\s*$|\s+[Ll][Vv][Ll]\s*(\d+)\s*$");
                    string name = lv.Success ? part[..lv.Index].Trim() : part;
                    int? level = lv.Success ? int.Parse(lv.Groups[1].Success ? lv.Groups[1].Value : lv.Groups[2].Value) : null;
                    Match grade = Regex.Match(name, @"^(Timber|Cloth)\s+lvl\s*(\d+)$|^LvL\s*(\d+)\s+(Cloth)$", RegexOptions.IgnoreCase);
                    if (grade.Success) name = grade.Groups[1].Success ? $"Level {grade.Groups[2].Value} {grade.Groups[1].Value}" : $"Level {grade.Groups[3].Value} {grade.Groups[4].Value}";
                    string? key = ResearchItemKey(name) ?? ResearchItemKey("Normal " + name);
                    if (key != null && _discoveryKeys!.Contains(key) && !levelOf.ContainsKey(key)) { skipped.Add(part + " (a conch discovery)"); continue; }
                    if (key != null && !KnownItem(key) && level is int fishLevel && lv.Groups[1].Success)
                    {
                        // A fish the server did not know yet (only six were): priced and pictured as the generator's fish [low].
                        EnsureItem(key, PhotoOfItem(key) is > 0 and int p ? p : PhotoOfItem("IDName00003422"), 20 + 20 * fishLevel, "Material", 11, fishLevel,
                            $"fish of level {fishLevel}: {Cite(row)}; price 20+20*L and photo of Fish [low]");
                        levelOf.TryAdd(key, fishLevel);
                    }
                    if (key == null || !KnownItem(key)) { skipped.Add(part); continue; }
                    int at = level ?? (levelOf.TryGetValue(key, out int l) ? Math.Max(1, (l + 2) / 3) : 1);
                    if (!yields.Any(y => y.Item == key)) yields.Add(new YieldOut { Item = key, Level = Math.Clamp(at, 1, 10) });
                }
                if (yields.Count < 2) { Unmatched("gathering", row, $"{place}: yields not resolved ({string.Join(", ", skipped)})"); continue; }
                // The page lists the notable catches; the generic low catches below its lowest level stay so a beginner
                // still catches something there [low].
                int lowest = yields.Min(y => y.Level);
                var kept = node.Yields.Where(y => y.Level < lowest && yields.All(n => n.Item != y.Item)).ToList();
                if (kept.Count > 0) skipped.Add("kept below level " + lowest + ": " + string.Join(", ", kept.Select(y => NameOf(y.Item))) + " [low]");
                node.Yields = yields.Concat(kept).OrderBy(y => y.Level).ThenBy(y => y.Item, StringComparer.Ordinal).ToList();
                node.Source = node.Source.Replace("the whole scene is a fishing ground [low]", "the whole scene is a fishing ground [low: no spots]")
                    + $"; catches by level '{row.Text("yields")}': {Cite(row)}" + (skipped.Count > 0 ? "; not caught here / kept: " + string.Join(", ", skipped) : "");
                Updated("gathering");
                continue;
            }
            if (skill is "SKILL_MINING" or "SKILL_LUMBER")
            {
                Match range = Regex.Match(row.Text("resource_level"), @"(\d+)\s*to\s*(\d+)");
                string? town = FindPlace(Regex.Replace(place, @"\s+Suburb$", ""));
                var nodes = town == null ? new List<NodeOut>() : _nodes.Where(n => n.Skill == skill && PlaceOfScene(n.Scene) == town && _scenes[n.Scene].Kind == "suburb").ToList();
                if (!range.Success || nodes.Count == 0) { Unmatched("gathering", row, $"{place} {skill} (no node in the server data)"); continue; }
                int lo = int.Parse(range.Groups[1].Value), hi = int.Parse(range.Groups[2].Value);
                foreach (NodeOut node in nodes)
                {
                    var outside = node.Yields.Where(y => y.Level < lo || y.Level > hi).ToList();
                    if (outside.Count == 0) { Confirmed("gathering"); continue; }
                    // A material only this node yields stays: its documented suburbs have no district mark in the client, so
                    // dropping it would leave it ungatherable anywhere [server].
                    var orphans = outside.Where(y => !_nodes.Any(n => n != node && n.Skill == skill && n.Yields.Any(o => o.Item == y.Item && (o.Level >= lo || n.Scene != node.Scene)))).ToList();
                    var drop = outside.Except(orphans).ToList();
                    foreach (YieldOut kept in orphans) lost.TryAdd(kept.Item, $"{skill} {NameOf(kept.Item)} (level {kept.Level})");
                    if (drop.Count == 0)
                    {
                        node.Source += $"; documented material levels {lo}-{hi} ({Cite(row)}); higher levels kept: no node of their suburbs [server]";
                        Confirmed("gathering");
                        continue;
                    }
                    node.Yields = node.Yields.Except(drop).ToList();
                    node.Source = node.Source.Replace("yields by level [low]", $"yields: material levels {lo}-{hi} ({Cite(row)}), others kept where no other node has them [server]");
                    Updated("gathering");
                }
                continue;
            }
            // Planting: the crop is the seed sown, not the place; the rows say where wild seeds are found (kept as notes).
            Unmatched("gathering", row, $"{place} {skill}: '{row.Text("yields")}' (planting follows the seed, not the district)");
        }
        // Materials now nobody gathers (no node lists them): the documented suburbs that would have them have no district mark.
        if (lost.Count > 0)
            _worldConflicts.Add($"gathering: {lost.Count} material(s) outside the documented levels of Athens/Istanbul/Alexander/Barcelona kept there, their suburbs (Hamburg, Lisbon, Cape Town, ...) have no district mark: {string.Join(", ", lost.Values.Take(8))}");
    }

    // ----------------------------------------------------------------- NPCs

    private void ApplyWorld070Npcs(ResearchWorld070Tables w)
    {
        foreach (ResearchRow row in w.Npcs.Where(r => r.Text("role") != "Trader"))
        {
            string name = row.Text("npc_name");
            if (name.Any(c => c > 0x7e))
            {
                // 17173 authenticator list (Chinese names, landmark text): a cross-check of the English rows only.
                Unmatched("npcs", row, $"{name} ({row.Text("port")}, {row.Text("location_description")}): Chinese landmark row, cross-check only");
                continue;
            }
            string? place = FindPlace(Regex.Replace(row.Text("port"), @"\s*\(.*$|\s+Port$", ""));
            List<NpcOut> named = _npcs.Where(n => Norm(n.Name) == Norm(name)).ToList();
            NpcOut? npc = named.FirstOrDefault(n => place != null && PlaceOfScene(n.Scene) == place);
            if (npc == null)
            {
                Unmatched("npcs", row, named.Count > 0
                    ? $"{name}: research {row.Text("port")}, the server's {name} stands in {string.Join("/", named.Select(n => PlaceOfScene(n.Scene)))}"
                    : $"{name} ({row.Text("role")}, {row.Text("port")}): no such NPC");
                continue;
            }
            Match at = Regex.Match(row.Text("location_description"), @"^(\w+)\s*\(\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*\)");
            if (!at.Success) { Confirmed("npcs"); continue; }
            string kind = at.Groups[1].Value.ToLowerInvariant() switch { "tavern" => "tavern", "dock" => "dock", "port" => "dock", _ => "city" };
            SceneInfo? scene = _scenes.GetValueOrDefault(npc.Scene);
            if (scene == null || !(scene.Kind == kind || (kind == "city" && scene.Kind is "city" or "island")))
            {
                _worldConflicts.Add($"npc {name}: research spot in the {kind} of {place} ({Cite(row)}), the server's NPC is in {scene?.Kind} {npc.Scene}: kept");
                continue;
            }
            float x = float.Parse(at.Groups[2].Value, CultureInfo.InvariantCulture), z = float.Parse(at.Groups[3].Value, CultureInfo.InvariantCulture);
            if (scene.Surface?.Snap(x, z) is not System.Numerics.Vector3 ground)
            {
                _worldConflicts.Add($"npc {name}: research spot ({x}, {z}) is off the walk patch of {npc.Scene} ({Cite(row)}): kept");
                continue;
            }
            npc.Source = Regex.Replace(npc.Source, @"position near the [^\[;]*\[low\]", $"position ({x}, {z}): {Cite(row)}");
            if (!npc.Source.Contains(row.Table, StringComparison.Ordinal)) npc.Source += $"; position ({x}, {z}): {Cite(row)}";
            (npc.X, npc.Y, npc.Z) = (R2(x), R2(ground.Y), R2(z));
            Updated("npcs");
        }
    }

    // ----------------------------------------------------------------- discoveries

    private static readonly Regex Coordinates = new(@"(-?\d+(?:\.\d+)?)\s*[,，;；/ ]\s*(-?\d+(?:\s?\.\d+)?)", RegexOptions.Compiled);

    private void ApplyWorld070Discoveries(ResearchWorld070Tables w)
    {
        var ports = _ports.Where(p => p.Map > 0 && _scenes.ContainsKey(p.Map)).ToList();
        var done = new Dictionary<int, int>();
        int gradeDiffers = 0;
        foreach (ResearchRow row in w.Discoveries)
        {
            string name = row.Text("name").Trim();
            List<DiscoveryOut> hits = AllChineseKeys(name).SelectMany(k => _discoveries.Where(d => d.Key == k)).Distinct().ToList();
            if (hits.Count == 0) { Unmatched("discoveries", row, $"{name} ({row.Text("location_description")})"); continue; }
            Match c = Coordinates.Match(row.Text("coordinates"));
            if (!c.Success) c = Coordinates.Match(row.Text("location_description"));
            if (!c.Success) { Unmatched("discoveries", row, $"{name}: no coordinates"); continue; }
            float x = float.Parse(c.Groups[1].Value, CultureInfo.InvariantCulture), z = float.Parse(c.Groups[2].Value.Replace(" ", ""), CultureInfo.InvariantCulture);
            PortOut? near = ports.OrderBy(p => (p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z)).FirstOrDefault();
            float distance = near == null ? float.MaxValue : MathF.Sqrt((near.X - x) * (near.X - x) + (near.Z - z) * (near.Z - z));
            if (near == null || distance > 600f) { Unmatched("discoveries", row, $"{name}: ({x}, {z}) is {distance:0} from the nearest port"); continue; }
            foreach (DiscoveryOut d in hits)
            {
                // (The catalogue repeats some discoveries under one id: every copy moves with its row.)
                if (done.TryGetValue(d.Id, out int first) && first != row.Index) { _worldConflicts.Add($"discovery {d.Name}: second research spot ({x}, {z}) ({Cite(row)}) ignored"); continue; }
                done[d.Id] = row.Index;
                string grade = row.Text("grade");
                Match g = Regex.Match(grade, @"^(\d+)(?:-(\d+))?$");
                if (g.Success && (d.Grade < int.Parse(g.Groups[1].Value) || d.Grade > int.Parse(g.Groups[g.Groups[2].Success ? 2 : 1].Value))) gradeDiffers++;
                if (d.Scene == near.Map && d.X == R2(x) && d.Z == R2(z)) continue;
                d.Scene = near.Map;
                (d.X, d.Z) = (R2(x), R2(z));
                d.Source = Regex.Replace(d.Source, @"spot near [^;]*\[low\]", $"spot ({x}, {z}) '{row.Text("location_description")}' on the world map near {near.Place}: {Cite(row)}");
                Updated("discoveries");
            }
        }
        if (gradeDiffers > 0) _worldConflicts.Add($"discoveries: {gradeDiffers} research grade band(s) differ from finding_*.ini (client grade kept)");
    }

    private IEnumerable<string> AllChineseKeys(string name)
    {
        if (!_client.Exists("ini/window/MAPPED/mapped.ini")) yield break;
        _chineseAll ??= BuildChineseAll();
        if (_chineseAll.TryGetValue(name, out List<string>? keys)) foreach (string k in keys) yield return k;
    }

    private Dictionary<string, List<string>>? _chineseAll;

    private Dictionary<string, List<string>> BuildChineseAll()
    {
        var all = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        string text = Encoding.GetEncoding(936).GetString(File.ReadAllBytes(_client.Path("ini/window/MAPPED/mapped.ini")));
        string? section = null;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r').Trim();
            if (line.StartsWith('[') && line.EndsWith(']')) { section = line[1..^1]; continue; }
            if (section == null || !line.StartsWith("name=", StringComparison.OrdinalIgnoreCase)) continue;
            string n = line[5..].Trim();
            if (n.Length == 0) continue;
            if (!all.TryGetValue(n, out List<string>? list)) all[n] = list = new List<string>();
            if (!list.Contains(section)) list.Add(section);
        }
        return all;
    }

    // ----------------------------------------------------------------- quests

    private static readonly Dictionary<string, string> ResearchSkills = new(StringComparer.Ordinal)
    {
        ["SKILL_ELOQUENCE"] = "SKILL_SPEECHCRAFT", ["SKILL_BATTLE"] = "SKILL_SEABATTLE", ["SKILL_MANEUVER"] = "SKILL_NAVIGATE",
        ["SKILL_VOYAGE"] = "SKILL_NAVIGATE", ["PROFESSION"] = "PROFESSION",
    };

    private static readonly Regex GuessedRewards = new(@"(?:rewards|counts and rewards)(?: from the wiki capped to 2x the goods' value)? \[(?:low|estimate)\]", RegexOptions.Compiled);

    private void ApplyWorld070Quests(ResearchWorld070Tables w)
    {
        // 1) candidates per row: id; the 17173 title the 2007 import matched (sec5, by city); StrategyWiki city + goods (+count); name.
        var sec5 = new Dictionary<string, List<QuestOut>>(StringComparer.Ordinal);
        foreach (QuestOut q in _quests)
            if (Regex.Match(q.Source, @"sec5_17173_alliance_quests_2005_2007 #\d+ \(.*?\) \[\w+\] '([^']+)'") is { Success: true } m)
            {
                if (!sec5.TryGetValue(m.Groups[1].Value, out List<QuestOut>? list)) sec5[m.Groups[1].Value] = list = new List<QuestOut>();
                list.Add(q);
            }
        string CityOf(QuestOut q) => Regex.Match(q.Source, @"task\.ini \d+ '([^#']+)#").Groups[1].Value.Trim();
        string GiverCity(ResearchRow r)
        {
            string city = Regex.Match(r.Text("notes"), @"city=([^;]+)").Groups[1].Value.Trim();
            if (city.Length == 0) city = Regex.Replace(r.Text("giver"), @"\s*(Merchant|Warrior|Adventurer|Labour|Labor|Ares)\s*(Guild|Alliance).*$", "", RegexOptions.IgnoreCase).Trim();
            return FindPlace(city) ?? city;
        }
        var pairs = new List<(ResearchRow Row, QuestOut Quest, string How)>();
        foreach (ResearchRow row in w.Quests)
        {
            string how;
            List<QuestOut> hits;
            if (row.Int("quest_id") is int id && _quests.Where(q => q.Id == id).ToList() is { Count: 1 } byId)
            {
                if (Norm(byId[0].Name) != Norm(row.Text("quest_name"))) { Unmatched("quests", row, $"id {id} '{row.Text("quest_name")}' is '{byId[0].Name}' here"); continue; }
                // an id the sheet's maker took from a task of the same English name in another city or guild (61002 "Purchase Goods"
                // of the Bordeaux Ares alliance had the 3,000,000 of Aden's Merchant Guild)
                string here = CityOf(byId[0]), there = GiverCity(row), guild = row.Text("giver");
                bool otherCity = id >= 60000 && here.Length > 0 && FindPlace(there) is { } a && FindPlace(here) is { } b && a != b;
                bool otherGuild = id >= 60000 && (guild.Contains("Merchant", StringComparison.Ordinal) && id / 10000 != 7 || guild.Contains("Ares", StringComparison.Ordinal) && id / 10000 != 6);
                if (otherCity || otherGuild) { Unmatched("quests", row, $"id {id} '{row.Text("quest_name")}' is a task of {here}, the row is {guild}'s"); continue; }
                (hits, how) = (byId, "id");
            }
            else if (Regex.Match(row.Text("notes"), @"CN=([^;]+)") is { Success: true } cn && sec5.TryGetValue(cn.Groups[1].Value.Trim(), out var byTitle))
            {
                string city = GiverCity(row);
                hits = byTitle.Count == 1 ? byTitle : byTitle.Where(q => CityOf(q) == city).ToList();
                how = "17173 title";
            }
            else if (row.Text("source_url").Contains("strategywiki", StringComparison.OrdinalIgnoreCase))
            {
                string city = GiverCity(row);
                string good = Norm(row.Text("kill_or_collect_target").Split(',', ';')[0]);
                int count = row.Int("count") ?? 0;
                var inCity = _quests.Where(q => CityOf(q) == city).ToList();
                var byGood = inCity.Where(q => good.Length > 0 && (q.Item ?? q.TargetName) is { } t && KeyOf(good) == t).ToList();
                hits = byGood.Count > 1 ? byGood.Where(q => q.Count == count).ToList() : byGood;
                how = "city and goods";
                if (hits.Count != 1) { hits = inCity.Where(q => Norm(q.Name) == Norm(row.Text("quest_name"))).ToList(); how = "city and name"; }
            }
            else
            {
                hits = _quests.Where(q => Norm(q.Name) == Norm(row.Text("quest_name"))).ToList();
                how = "name";
            }
            if (hits.Count != 1) { Unmatched("quests", row, $"'{row.Text("quest_name")}' ({row.Text("giver")}){(hits.Count > 1 ? $": {hits.Count} candidates" : "")}"); continue; }
            pairs.Add((row, hits[0], how));
        }
        // 2) one research row per quest: a quest two rows claim is ambiguous (generic 17173 titles) and stays.
        foreach (var group in pairs.GroupBy(p => p.Quest.Id))
        {
            if (group.Count() > 1)
            {
                foreach (var p in group) Unmatched("quests", p.Row, $"'{p.Row.Text("quest_name")}' and {group.Count() - 1} other row(s) all match quest {group.Key}");
                continue;
            }
            (ResearchRow row, QuestOut quest, string how) = group.First();
            int? silver = Whole(row.Text("silver")), exp = Whole(row.Text("experience")), rep = Whole(row.Text("reputation")), count = row.Int("count");
            // Labour rows of the 17173 table lost their silver into the reputation column ("r400000"): not used.
            if (rep is > 5000 && silver == null) { Unmatched("quests", row, $"'{row.Text("quest_name")}': reputation {rep} without silver (columns shifted)"); continue; }
            // Shifted 17173 cells repeat one number in two columns (silver = reputation, EXP = reputation) or leave a stray
            // digit ("EXP 2", "reputation 4"): such rows are not used.
            if ((rep is > 0 && (rep == silver || rep == exp)) || exp is > 0 and < 50 || rep is > 0 and < 10 || rep > 5000)
            {
                Unmatched("quests", row, $"'{row.Text("quest_name")}': silver {silver} EXP {exp} reputation {rep} look shifted between columns");
                continue;
            }
            if (!GuessedRewards.IsMatch(quest.Source))
            {
                bool differs = (silver is int s && s != quest.Gold) || (exp is int e && e != quest.Experience) || (rep is int r && r != quest.Reputation);
                if (differs) _worldConflicts.Add($"quest {quest.Id} '{quest.Name}': research silver {silver} EXP {exp} rep {rep} ({Cite(row)}) vs sourced {quest.Gold}/{quest.Experience}/{quest.Reputation}: kept");
                else Confirmed("quests");
                continue;
            }
            var changes = new List<string>();
            // A lone silver cell that repeats the quest's own reputation or EXP is a shifted cell too.
            if (silver is int lone && lone > 0 && ((rep == null && lone == quest.Reputation) || (exp == null && lone == quest.Experience)))
            {
                Unmatched("quests", row, $"'{row.Text("quest_name")}': silver {lone} repeats the quest's reputation/EXP (shifted cell)");
                continue;
            }
            if (silver is int g && g != quest.Gold) { changes.Add($"silver {quest.Gold}->{g}"); quest.Gold = g; }
            if (exp is int x && x != quest.Experience) { changes.Add($"EXP {quest.Experience}->{x}"); quest.Experience = x; }
            if (rep is int rr && rr != quest.Reputation) { changes.Add($"reputation {quest.Reputation}->{rr}"); quest.Reputation = rr; }
            if (ResearchSkills.TryGetValue(row.Text("experience_skill"), out string? skill) && exp is > 0 && quest.Skill != skill)
            {
                changes.Add($"skill {quest.Skill}->{skill}");
                quest.Skill = skill;
            }
            if (how == "city and goods" && count is int n && n > 0 && n != quest.Count && quest.Kind == "Bring") { changes.Add($"count {quest.Count}->{n}"); quest.Count = n; }
            string items = row.Text("items");
            if (items.Length > 0 && (quest.RewardItems == null || quest.RewardItems.Count == 0))
            {
                var rewards = new List<QuestItemOut>();
                bool all = true;
                foreach (string part in items.Split(';'))
                {
                    Match im = Regex.Match(part.Trim(), @"^(.*?)(?:\s*x\s*(\d+))?$");
                    string itemName = im.Groups[1].Value.Trim();
                    if (itemName.Length == 0) continue;
                    string? key = itemName.Any(ch => ch > 0x7e) ? KeyOfChinese(itemName) : ResearchItemKey(itemName);
                    if (key == null || !KnownItem(key)) { all = false; break; }
                    rewards.Add(new QuestItemOut { Name = key, Amount = im.Groups[2].Success ? int.Parse(im.Groups[2].Value) : 1 });
                }
                if (all && rewards.Count > 0)
                {
                    quest.RewardItems = rewards;
                    if (row.Text("notes").Contains("CHOOSE-ONE", StringComparison.Ordinal) && rewards.Count > 1) quest.RewardChoice = true;
                    changes.Add("items " + string.Join(", ", rewards.Select(r => $"{NameOf(r.Name)} x{r.Amount}")));
                }
                else _worldConflicts.Add($"quest {quest.Id}: reward items '{items}' ({Cite(row)}) not all known: not given");
            }
            if (changes.Count == 0) { Confirmed("quests"); quest.Source = GuessedRewards.Replace(quest.Source, $"rewards confirmed by {Cite(row)}", 1); continue; }
            quest.Source = GuessedRewards.Replace(quest.Source, $"rewards ({string.Join(", ", changes)}): {Cite(row)} matched by {how}", 1);
            Updated("quests");
        }
    }

    // ----------------------------------------------------------------- rules

    private void ApplyWorld070Rules(ResearchWorld070Tables w)
    {
        // Where each rule row went: a setting it confirms or sets, or nothing the server has.
        static string Mapping(ResearchRow r) => r.Text("rule") switch
        {
            var s when s.StartsWith("Smelting") => "generated recipes.json: smelting recipes SuccessPercent 0 (always)",
            var s when s.StartsWith("Crafting success") => "generated recipes.json Rules (SuccessPerLevelPercent, MaxSuccessPercent) and base SuccessPercent",
            var s when s.StartsWith("Phase 1 and Phase 2") => "confirms rules.json Skills.PhaseOneCap 31 / PhaseTwoCap 100 (0.70: research070.json Patches.SkillCap 120)",
            var s when s.StartsWith("Phase 2 skill promotion") => "confirms rules.json Skills.PromotedSkillLimit 7, FreePromotions 6, PaidPromotionFee 5,000,000",
            var s when s.StartsWith("Stunt points") => "confirms rules.json Skills.LevelsPerStuntPoint 4 and the Athens tutor's stunt cap 3 (skills.json Tutors)",
            var s when s.StartsWith("Skill title promotion") => "confirms rules.json Skills.TitleFees / TitleReputation",
            var s when s.StartsWith("Noble title") => "confirms rules.json Nobility (Rep 50R^4, Amity 4+8R, fee 200R^4)",
            var s when s.StartsWith("Ship cargo weight") => "confirms seanpcs.json OverloadPercent 70",
            var s when s.StartsWith("Land death reputation") => "confirms rules.json Character.DeathReputationLossPercent (3%, 17173 zt2-1)",
            var s when s.StartsWith("Port trade tax") => "confirms economy.json Rules.AmityPercentPer10 (amity lowers the port tax)",
            var s when s.StartsWith("Tool durability") => "confirms the server rule (gathering tools are unrepairable)",
            var s when s.StartsWith("Total character skills") => "confirms skills.json (17 skills)",
            _ => "no server setting: note only",
        };
        foreach (ResearchRow row in w.Rules)
        {
            string mapping = Mapping(row);
            _worldRules.Add(new { Topic = row.Text("topic"), Rule = row.Text("rule"), Value = row.Text("value"), Applied = mapping, Source = Cite(row) });
            if (mapping.StartsWith("confirms", StringComparison.Ordinal)) Confirmed("rules");
            else if (mapping.StartsWith("generated", StringComparison.Ordinal)) Updated("rules");
            else Unmatched("rules", row, $"{row.Text("topic")}: {row.Text("rule")}");
        }
    }
}
