using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// NPC shop stock from the BBO-Wiki live world survey (research-070/bbo-live/shop_survey.csv, condensed from the read-only
/// BBO-Wiki notebook by tools/analysis/bbo_wiki_survey.py: every slot of every tab and page of the city and port NPC shops
/// the survey reached on the Bounty Bay Online English live server, 2026-12-15..17). BBO is a later version, so the survey
/// only ADDS: an article it shows at an NPC is put on that NPC's shelf when it is a 0.70 server article and the NPC lacks it;
/// nothing the 0.70 / period sources put on a shelf is removed (articles the survey did not see are listed in
/// research070.json BboSurvey "NotSeen" for review). Not taken over: names without a 0.70 server article (BBO-era items),
/// BBO "(Old)" armour sets (BBO renamed its older sets; their 0.70 namesakes are other items), the nine telescopes (the
/// earlier decision in Generator.BboLive070: 0.70 handbook routes and the Tortue item-store list take precedence), Pet
/// Merchant stock (no 0.70 shop NPC of that role) and the shipyard tabs (ship arms follow Generator.ShipArms). The survey's
/// unit price of each article is kept (_bboSurveyPrice) for the gatherables' NPC price (Generator.BotEconomy070).
/// Source of every addition: ShopSources.BboSurvey; counts in summary.json "BBO survey shops".
/// </summary>
public sealed partial class Generator
{
    private const string BboSurveySource = "BBO-Wiki live world survey 2026-12-15..17 (research-070/bbo-live/shop_survey.csv)";
    private readonly Dictionary<string, int> _bboSurveyPrice = new(StringComparer.Ordinal);
    private readonly List<object> _bboSurveyShops = new();
    private readonly List<string> _bboSurveyNotes = new();

    private static readonly Dictionary<string, string> BboSurveyZones = new(StringComparer.OrdinalIgnoreCase)
    {
        // BBO moved these cities' NPCs into the port scene; 0.70 has them in the city scene (BBO-Wiki journey.py LIVE_AREA)
        ["Amsterdam Port"] = "Amsterdam City",
        ["Bordeaux Port"] = "Bordeaux City",
    };

    private static readonly Dictionary<string, string> BboSurveyRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Item Seller"] = "Items Store",
        ["Weaponsmith"] = "Weapon Store",
    };

    private static readonly Dictionary<string, int> BboSurveyTabs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Equipment"] = 15, ["Material"] = 23, ["Item"] = 17,
    };

    /// <summary>0.70 articles the survey shows that stay off the shelves (see the class summary).</summary>
    private static readonly HashSet<string> BboSurveyNotTaken = new(StringComparer.Ordinal)
    {
        "IDName00004798", "IDName00004799", "IDName00004800", "IDName00004801", "IDName00004802",
        "IDName00004803", "IDName00004804", "IDName00004805", "IDName00004806",
        // Level 10 clothing pattern: BBO sells the whole Level 1-10 ladder (and Level 1-10 hat plans); 0.70 has a server
        // article only for level 10, so a lone top tier would sit on the shelf (sewing uses the moulds in 0.70 makingitem.ini)
        "IDName_CJ002140",
    };

    /// <summary>OCR-tolerant comparison key (same rule as tools/analysis/bbo_wiki_survey.py).</summary>
    private static string BboSurveyKey(string title)
    {
        string s = title.ToLowerInvariant().Replace("lron", "iron", StringComparison.Ordinal);
        if (s == "yessel") s = "vessel"; // OCR: the survey reads the Vessel's V as Y
        s = Regex.Replace(s, @"([a-z])(\d)", "$1 $2");
        return Regex.Replace(s, @"[^a-z0-9]+", " ").Trim();
    }

    private void ApplyBboSurveyShops070()
    {
        string path = Path.Combine(_gameFolder, "research-070", "bbo-live", "shop_survey.csv");
        if (!File.Exists(path)) { _notes.Add("BBO survey shops (research-070/bbo-live/shop_survey.csv) missing: not applied"); return; }
        List<List<string>> cells = ResearchWorld070Tables.ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('\uFEFF'));
        List<string>? header = null;
        var rows = new List<Dictionary<string, string>>();
        foreach (List<string> line in cells)
        {
            if (line.Count == 0 || line[0].TrimStart().StartsWith('#') || line.All(string.IsNullOrWhiteSpace)) continue;
            if (header == null) { header = line.Select(h => h.Trim().ToLowerInvariant()).ToList(); continue; }
            var row = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int c = 0; c < header.Count; c++) row[header[c]] = c < line.Count ? line[c].Trim() : "";
            rows.Add(row);
        }

        var byKey = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach ((string key, string name) in _client.Names)
        {
            string k = BboSurveyKey(name);
            if (k.Length == 0) continue;
            if (!byKey.TryGetValue(k, out List<string>? keys)) byKey[k] = keys = new List<string>();
            keys.Add(key);
        }

        // the survey's unit price per article (most often read), for every shop the survey saw
        var prices = new Dictionary<string, Dictionary<int, int>>(StringComparer.Ordinal);
        int shops = 0, added = 0;
        var unmatched = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var group in rows.GroupBy(r => (Zone: r.GetValueOrDefault("zone", ""), Npc: r.GetValueOrDefault("npc", ""))))
        {
            string zone = BboSurveyZones.GetValueOrDefault(group.Key.Zone, group.Key.Zone);
            string role = BboSurveyRoles.GetValueOrDefault(group.Key.Npc, group.Key.Npc);
            List<NpcOut> targets = _npcs.Where(n => n.Shop != null && _scenes.TryGetValue(n.Scene, out SceneInfo? s)
                                                    && string.Equals(s.Name, zone, StringComparison.OrdinalIgnoreCase)
                                                    && (string.Equals(n.Role, role, StringComparison.OrdinalIgnoreCase) || string.Equals(n.Name, role, StringComparison.OrdinalIgnoreCase)))
                                        .ToList();
            var stock = new HashSet<string>(StringComparer.Ordinal);
            var notTaken = new SortedSet<string>(StringComparer.Ordinal);
            var seen = new Dictionary<int, List<string>>();
            foreach (Dictionary<string, string> row in group)
            {
                string title = row.GetValueOrDefault("item", "");
                if (title.Contains("(Old)", StringComparison.OrdinalIgnoreCase)) { notTaken.Add(title + " (BBO (Old) set)"); continue; }
                string? key = BboSurveyArticle(title, byKey, targets.Count == 1 ? targets[0] : null);
                if (key == null) { notTaken.Add(title + " (no 0.70 server article)"); unmatched.Add(title); continue; }
                if (int.TryParse(row.GetValueOrDefault("unit_price", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out int price) && price > 0
                    && int.TryParse(row.GetValueOrDefault("readings", "1"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int readings))
                {
                    if (!prices.TryGetValue(key, out Dictionary<int, int>? votes)) prices[key] = votes = new Dictionary<int, int>();
                    votes[price] = votes.GetValueOrDefault(price) + Math.Max(1, readings);
                }
                if (!BboSurveyTabs.TryGetValue(row.GetValueOrDefault("tab", ""), out int view)) continue;
                if (BboSurveyNotTaken.Contains(key)) { notTaken.Add($"{title} (kept off: BboSurveyNotTaken)"); continue; }
                if (!seen.TryGetValue(view, out List<string>? list)) seen[view] = list = new List<string>();
                if (!list.Contains(key)) list.Add(key);
                stock.Add(key);
            }
            if (group.Key.Npc is "Shipyard Boss" or "Pet Merchant") continue; // prices kept, stock not taken over
            if (targets.Count != 1)
            {
                _bboSurveyNotes.Add($"{group.Key.Zone} {group.Key.Npc}: {targets.Count} generated shop NPC(s) of that role there: not applied");
                continue;
            }
            NpcOut npc = targets[0];
            var had = npc.Shop!.Values.SelectMany(v => v).ToHashSet(StringComparer.Ordinal);
            var newOnes = new List<string>();
            foreach ((int view, List<string> keys) in seen.OrderBy(p => p.Key))
            {
                // copied stock shares its shelf lists between NPCs: give this NPC its own list before adding
                List<string> shelf = npc.Shop.TryGetValue(view, out List<string>? old) ? new List<string>(old) : new List<string>();
                foreach (string key in keys.Where(k => !had.Contains(k)).OrderBy(k => k, StringComparer.Ordinal))
                {
                    shelf.Add(key);
                    newOnes.Add(key);
                }
                npc.Shop[view] = shelf;
            }
            var notSeen = had.Where(k => !stock.Contains(k)).Select(k => $"{_client.Name(k) ?? k} {k}").OrderBy(s => s, StringComparer.Ordinal).ToList();
            shops++;
            added += newOnes.Count;
            if (newOnes.Count > 0)
                (npc.ShopSources ??= new Dictionary<string, string>())["BboSurvey"] =
                    $"{BboSurveySource}: {group.Key.Zone} {group.Key.Npc}, added {string.Join(", ", newOnes.Select(k => _client.Name(k) ?? k))} [bbo-live, medium]";
            _bboSurveyShops.Add(new
            {
                Zone = group.Key.Zone, SurveyNpc = group.Key.Npc, Npc = npc.Name, npc.Id, npc.Scene,
                Added = newOnes.Select(k => $"{k} {_client.Name(k)}").ToList(),
                NotSeen = notSeen,
                NotTaken = notTaken.ToList(),
            });
        }
        foreach ((string key, Dictionary<int, int> votes) in prices)
            _bboSurveyPrice[key] = votes.OrderByDescending(v => v.Value).ThenBy(v => v.Key).First().Key;
        _notes.Add($"BBO survey shops: {shops} NPC shop(s) compared with {BboSurveySource}, {added} article(s) added, {_bboSurveyPrice.Count} unit price(s) read, "
                   + $"{unmatched.Count} listed name(s) without a 0.70 server article" + (_bboSurveyNotes.Count > 0 ? "; " + string.Join("; ", _bboSurveyNotes) : ""));
    }

    /// <summary>The 0.70 server article a survey title names (the one already on the NPC's shelf first), else null.</summary>
    private string? BboSurveyArticle(string title, Dictionary<string, List<string>> byKey, NpcOut? npc)
    {
        if (!byKey.TryGetValue(BboSurveyKey(BboLiveRenames.GetValueOrDefault(title, title)), out List<string>? keys)) return null;
        HashSet<string> shelf = npc?.Shop?.Values.SelectMany(v => v).ToHashSet(StringComparer.Ordinal) ?? new HashSet<string>(StringComparer.Ordinal);
        return keys.Where(IsServerArticle).OrderBy(k => shelf.Contains(k) ? 0 : 1).ThenBy(k => k, StringComparer.Ordinal).FirstOrDefault();
    }

    private object BboSurveyReport() => new { Source = BboSurveySource, Shops = _bboSurveyShops, Prices = _bboSurveyPrice, Notes = _bboSurveyNotes };
}
