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
/// BBO "(Old)" armour sets (BBO renamed its older sets; their 0.70 namesakes are other items), Pet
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
        // Level 10 clothing pattern: BBO sells the whole Level 1-10 ladder (and Level 1-10 hat plans); 0.70 has a server
        // article only for level 10, so a lone top tier would sit on the shelf (sewing uses the moulds in 0.70 makingitem.ini)
        "IDName_CJ002140",
    };

    /// <summary>Drawings and recipes that teach nothing in our game: their recipes are known with the skill alone, for no shop
    /// sells the article they belong to (RecipeBook.PlaceDrawings). BBO sells them; ours stay off every shelf (owner
    /// 2026-12-26) and the players' copies were bought back (Persistence.DrawingRefund). Names, pictures and prices stay.</summary>
    private static readonly HashSet<string> DrawingsThatTeachNothing = new(StringComparer.Ordinal)
    {
        "IDName00003658", "IDName00003664", // High-level Antidote and Incitantia Recipe
        "IDName00003758", "IDName00003761", // Battle and Warrior Uniform Drawing
    };

    /// <summary>The survey leaves them out itself; this is for the shelves other sources filled.</summary>
    private void TakeUselessDrawingsOffShelves()
    {
        int taken = 0;
        // copied stock may share its lists: a new list for the shop that loses something
        foreach (NpcOut npc in _npcs.Where(n => n.Shop != null))
            foreach (int view in npc.Shop!.Keys.ToList())
            {
                List<string> left = npc.Shop[view].Where(key => !DrawingsThatTeachNothing.Contains(key)).ToList();
                taken += npc.Shop[view].Count - left.Count;
                if (left.Count < npc.Shop[view].Count) npc.Shop[view] = left;
            }
        _notes.Add($"drawings that teach nothing: {DrawingsThatTeachNothing.Count} kept off the shelves, {taken} taken from stock of other sources");
    }

    /// <summary>
    /// Three drawings only a quest gave or wanted (85303, 95303, 85802), sold as well so that nobody is locked out (owner
    /// 2026-12-26). Temple Knight Armor and Helmet: Muscat Port as in BBO (shop_survey.csv), whose Item Seller the 0.70 map does not
    /// have, so its Weapon Store. Naval Captain Hat: the Item Shop of Reykjavik (city shop lists of 2008, sfvc/npcs_found.csv).
    /// </summary>
    private static readonly (int Npc, string Drawing)[] QuestDrawingShops =
    {
        (20383, "IDName00003779"), (20383, "IDName00003812"), (20033, "IDName00003816"),
    };

    private void SellQuestDrawings()
    {
        foreach ((int id, string drawing) in QuestDrawingShops)
        {
            NpcOut npc = _npcs.First(n => n.Id == id);
            npc.Shop ??= new();
            // copied stock may share its lists: a new one for this shop
            List<string> page = npc.Shop.GetValueOrDefault(17) ?? new();
            if (!page.Contains(drawing)) npc.Shop[17] = page.Append(drawing).ToList();
        }
        _notes.Add($"quest drawings: {QuestDrawingShops.Length} on sale as well");
    }

    /// <summary>The nine telescopes, level 1 to 9: BBO's blacksmiths and weaponsmiths sell all of them (owner 2026-12-25).</summary>
    private static readonly string[] Telescopes070 = Enumerable.Range(4798, 9).Select(n => $"IDName{n:D8}").ToArray();

    /// <summary>Weapon stores the survey did not reach, but whose telescopes the BBO server's recorded price lists show
    /// (docs/research/bbo-measured/npc_prices.csv and live-2026-12-24/npc_prices.csv): London and Dakar.</summary>
    private static readonly int[] BboMeasuredTelescopeScenes = { 1007001, 1038002 };

    /// <summary>Articles of the hand-made Athens shops that a shop with a copy of the Athens stock does not get: BBO shows them at
    /// the shops of its cities, nothing shows them at Reykjavik, in the colonies or at another copy (owner 2026-12-25).</summary>
    private static readonly HashSet<string> AthensOnly = new(Telescopes070.Append("IDName00003705"), StringComparer.Ordinal);

    /// <summary>OCR-tolerant comparison key (same rule as tools/analysis/bbo_wiki_survey.py).</summary>
    private static string BboSurveyKey(string title)
    {
        string s = title.ToLowerInvariant().Replace("lron", "iron", StringComparison.Ordinal);
        if (s == "yessel") s = "vessel"; // OCR: the survey reads the Vessel's V as Y
        if (s == "lookover") s = "look over"; // OCR: the telescope in four cities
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
                if (DrawingsThatTeachNothing.Contains(key)) { notTaken.Add($"{title} (kept off: teaches nothing)"); continue; }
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
        foreach (int scene in BboMeasuredTelescopeScenes)
        {
            NpcOut? store = _npcs.SingleOrDefault(n => n.Scene == scene && n.Shop != null && n.Role == "Weapon Store");
            if (store == null) { _bboSurveyNotes.Add($"scene {scene}: no weapon store for the measured telescopes"); continue; }
            List<string> shelf = store.Shop!.TryGetValue(15, out List<string>? old) ? new List<string>(old) : new List<string>();
            shelf.AddRange(Telescopes070.Where(key => IsServerArticle(key) && !shelf.Contains(key)));
            store.Shop[15] = shelf;
            (store.ShopSources ??= new Dictionary<string, string>())["Telescopes"] = "the nine telescopes: BBO server price lists, docs/research/bbo-measured/npc_prices.csv [bbo-live, high] (owner 2026-12-25)";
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
