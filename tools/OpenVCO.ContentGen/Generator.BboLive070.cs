using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// Shop stock the user saw on the live Bounty Bay Online English server (data/game/research-070/bbo-live/shops_observed.csv,
/// columns city, npc, tab, items, notes; "#" lines are comments; rows are added as the user travels). BBO is a later
/// version, so a list is applied only to the NPC it was seen at: all rows of one city + NPC role make up that NPC's whole
/// shop (tabs Equipment 15, Material 23, Item 17; tabs not listed are emptied), and only 0.70 server articles are kept.
/// Names are matched to the 0.70 namelist (case-insensitive) after the BBO-to-0.70 renames below; tier groups ("Ore 7 tiers",
/// "Wood (timber) 7 tiers", "Moulds Lv1-Lv10") expand to the 0.70 ladders. Telescope stock follows the earlier sources.
/// A name that is only a 0.70 namelist text without a server article (Crystal Vessel, Melting Activator, ...) or
/// not a 0.70 name at all is listed, never added. Runs last, so no later pass edits these shops. Source of every applied
/// shop: ShopSources.Stock "BBO live 2026-12-13 (user observation) ..."; counts in summary.json notes "BBO live shops",
/// details in research070.json BboLive.
/// </summary>
public sealed partial class Generator
{
    private const string BboLiveSource = "BBO live 2026-12-13 (user observation)";
    private readonly List<object> _bboLiveShops = new();
    private readonly List<string> _bboLiveNotes = new();

    /// <summary>BBO shop names whose 0.70 article has another name (the user: "same for axes hoes and hammers": the three
    /// tool tiers; the axe is the timber-felling axe).</summary>
    private static readonly Dictionary<string, string> BboLiveRenames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Inferior Axe"] = "Inferior Timber-felling Axe",
        ["Axe"] = "Timber Felling Axe",
        ["High-level Axe"] = "High-level Timber-Felling Axe",
    };

    /// <summary>Possible 0.70 counterparts of BBO names that have no 0.70 article under the BBO name (listed only).</summary>
    private static readonly Dictionary<string, string> BboLiveCounterparts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Small Medicine Kit"] = "Low-level Medic Kit (IDName00004697)",
        ["Medium Medicine Kit"] = "Secondary Medic Kit (IDName00004699)",
        ["Big Medicine Kit"] = "High-level Medic Kit (IDName00004701)",
        ["No-weight Potion"] = "No-Weight Potion DJ007129 / No-Weight Healing Potion DJ007214 (0.70 item mall, secF_item_mall_and_pets_070.csv)",
    };

    /// <summary>The 0.70 smelting ladder sold by smiths (Pig Iron level 1 ... Black Gold level 10; Sulphur and Saltpetre
    /// between them are not ores).</summary>
    private static readonly string[] BboLiveOreLadder =
    {
        "IDName00003823", "IDName00003824", "IDName00003825", "IDName00003826", "IDName00003827",
        "IDName00003828", "IDName00003830", "IDName00003831", "IDName00003833",
    };

    private static readonly Dictionary<string, int> BboLiveTabs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Equipment"] = 15, ["Material"] = 23, ["Item"] = 17,
    };

    private bool IsServerArticle(string key) => HandHasGoods(key) || _goods.ContainsKey(key);

    private void ApplyBboLiveShops070()
    {
        string path = Path.Combine(_gameFolder, "research-070", "bbo-live", "shops_observed.csv");
        if (!File.Exists(path)) { _notes.Add("BBO live shops (research-070/bbo-live/shops_observed.csv) missing: not applied"); return; }
        List<List<string>> cells = ResearchWorld070Tables.ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('\uFEFF'));
        List<string>? header = null;
        var rows = new List<(int Line, Dictionary<string, string> Row)>();
        for (int i = 0; i < cells.Count; i++)
        {
            List<string> line = cells[i];
            if (line.Count == 0 || line[0].TrimStart().StartsWith('#') || line.All(string.IsNullOrWhiteSpace)) continue;
            if (header == null) { header = line.Select(h => h.Trim().ToLowerInvariant()).ToList(); continue; }
            var row = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int c = 0; c < header.Count; c++) row[header[c]] = c < line.Count ? line[c].Trim() : "";
            rows.Add((i + 1, row));
        }

        // namelist text -> keys (every 0.70 name; server articles are picked from these)
        var byName = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, string name) in _client.Names)
        {
            string n = Regex.Replace(name.Trim(), @"\s+", " ");
            if (!byName.TryGetValue(n, out List<string>? keys)) byName[n] = keys = new List<string>();
            keys.Add(key);
        }

        int applied = 0, articles = 0, dropped = 0;
        foreach (var group in rows.GroupBy(r => (City: r.Row.GetValueOrDefault("city", ""), Npc: r.Row.GetValueOrDefault("npc", ""))))
        {
            List<NpcOut> targets = _npcs.Where(n => n.ShopSources != null && string.Equals(n.Role, group.Key.Npc, StringComparison.OrdinalIgnoreCase)
                                                    && string.Equals(PlaceOfScene(n.Scene), group.Key.City, StringComparison.OrdinalIgnoreCase)).ToList();
            if (targets.Count != 1)
            {
                _bboLiveNotes.Add($"{group.Key.City} {group.Key.Npc}: {targets.Count} generated NPC(s) of that role in that city: not applied");
                continue;
            }
            NpcOut npc = targets[0];
            var oldStock = npc.Shop?.Values.SelectMany(v => v).ToHashSet(StringComparer.Ordinal) ?? new HashSet<string>(StringComparer.Ordinal);
            var shop = new SortedDictionary<int, List<string>>();
            var missing = new List<string>();
            var lines = new List<int>();
            foreach ((int line, Dictionary<string, string> row) in group)
            {
                lines.Add(line);
                if (!BboLiveTabs.TryGetValue(row.GetValueOrDefault("tab", ""), out int tab))
                {
                    _bboLiveNotes.Add($"{group.Key.City} {group.Key.Npc} line {line}: unknown tab '{row.GetValueOrDefault("tab", "")}'");
                    continue;
                }
                if (!shop.TryGetValue(tab, out List<string>? shelf)) shop[tab] = shelf = new List<string>();
                foreach (string raw in row.GetValueOrDefault("items", "").Split(';').Select(s => s.Trim()).Where(s => s.Length > 0))
                {
                    List<string> keys = BboLiveResolve(raw, byName, oldStock, out string? why);
                    if (why != null) { missing.Add($"{raw} ({why})"); dropped++; }
                    foreach (string key in keys) if (!shelf.Contains(key)) shelf.Add(key);
                }
            }
            foreach (int view in new[] { 15, 23, 17 }) shop.TryAdd(view, new List<string>());
            string was = npc.ShopSources!.GetValueOrDefault("Stock") ?? "";
            var removed = oldStock.Where(k => !shop.Values.Any(v => v.Contains(k))).Select(k => $"{_client.Name(k) ?? k}").ToList();
            var added = shop.Values.SelectMany(v => v).Where(k => !oldStock.Contains(k)).Select(k => $"{_client.Name(k) ?? k}").ToList();
            npc.Shop = shop;
            foreach (string stale in new[] { "V4", "V5", "Moulds" }) npc.ShopSources.Remove(stale);
            int count = shop.Values.Sum(v => v.Count);
            npc.ShopSources["Stock"] = $"{BboLiveSource}: shops_observed.csv line(s) {string.Join("/", lines)}, {count} 0.70 article(s)"
                                       + (missing.Count > 0 ? $"; not sold (no 0.70 server article): {string.Join(", ", missing)}" : "")
                                       + $" [bbo-live, medium] (was: {was})";
            applied++;
            articles += count;
            _bboLiveShops.Add(new
            {
                City = group.Key.City, Npc = npc.Name, npc.Id, npc.Scene,
                Tabs = shop.ToDictionary(p => p.Key.ToString(CultureInfo.InvariantCulture), p => p.Value.Select(k => $"{k} {_client.Name(k)}").ToList()),
                NotSold = missing, Added = added, Removed = removed, Was = was,
            });
        }
        _notes.Add($"BBO live shops: {applied} NPC shop(s) set from user observations, {articles} article(s), {dropped} listed name(s) without a 0.70 server article"
                   + (_bboLiveNotes.Count > 0 ? "; " + string.Join("; ", _bboLiveNotes) : ""));
    }

    private object BboLiveReport() => new { Source = BboLiveSource, Shops = _bboLiveShops, Notes = _bboLiveNotes };

    /// <summary>One listed name to server article keys; <paramref name="why"/> says what was not sold.</summary>
    private List<string> BboLiveResolve(string raw, Dictionary<string, List<string>> byName, HashSet<string> oldStock, out string? why)
    {
        why = null;
        var result = new List<string>();
        var dropped = new List<string>();
        void AddKey(string key)
        {
            if (IsServerArticle(key)) result.Add(key);
            else dropped.Add($"{_client.Name(key) ?? key} {key}");
        }
        Match m;
        if ((m = Regex.Match(raw, @"^ore\b.*?(\d+)\s*tiers?", RegexOptions.IgnoreCase)).Success)
            foreach (string key in BboLiveOreLadder.Take(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))) AddKey(key);
        else if ((m = Regex.Match(raw, @"^(?:wood|timber)\b.*?(\d+)\s*tiers?", RegexOptions.IgnoreCase)).Success)
            for (int level = 1; level <= int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); level++) BboLiveByName($"Level {level} Timber", byName, oldStock, AddKey, dropped);
        else if ((m = Regex.Match(raw, @"^moulds?\s+lv\.?\s*(\d+)\s*-\s*(?:lv\.?\s*)?(\d+)", RegexOptions.IgnoreCase)).Success)
            for (int level = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); level <= int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture); level++)
                BboLiveByName($"Level {level} Mould", byName, oldStock, AddKey, dropped);
        else if (Regex.IsMatch(raw, @"^telescopes?\b.*\ball tiers", RegexOptions.IgnoreCase))
            dropped.Add(raw + " (later BBO stock; 0.70 handbook routes and the Tortue item-store list take precedence)");
        else
        {
            string name = BboLiveRenames.GetValueOrDefault(raw, raw);
            if (!BboLiveByName(name, byName, oldStock, AddKey, dropped))
                dropped.Add(BboLiveCounterparts.TryGetValue(raw, out string? other) ? $"not a 0.70 name; 0.70 counterpart may be {other}" : "not a 0.70 name");
        }
        if (dropped.Count > 0) why = string.Join(", ", dropped);
        return result;
    }

    /// <summary>Adds the server article named <paramref name="name"/> (the key already in stock first, else the lowest key);
    /// false when the 0.70 namelist has no such name.</summary>
    private bool BboLiveByName(string name, Dictionary<string, List<string>> byName, HashSet<string> oldStock, Action<string> add, List<string> dropped)
    {
        if (!byName.TryGetValue(name, out List<string>? keys)) return false;
        List<string> articles = keys.Where(IsServerArticle).OrderBy(k => oldStock.Contains(k) ? 0 : 1).ThenBy(k => k, StringComparer.Ordinal).ToList();
        if (articles.Count > 0) add(articles[0]);
        else dropped.Add($"0.70 name {name} ({string.Join("/", keys)}) has no server article");
        return true;
    }
}
