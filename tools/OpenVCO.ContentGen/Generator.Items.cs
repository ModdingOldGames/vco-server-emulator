using OpenVCO.Formats.I18n;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

public sealed partial class Generator
{
    /// <summary>Normalized English name -> item key, for items the server catalogue knows (items.json Goods or itemprops.json).</summary>
    private readonly Dictionary<string, string> _knownItems = new();
    /// <summary>Normalized English name -> trade-goods key (buyview.ini bales).</summary>
    private readonly Dictionary<string, (string Key, int Icon)> _bales = new();
    private readonly SortedDictionary<string, GoodsOut> _goods = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, Dictionary<string, object>> _itemProps = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, string> _goodsSources = new(StringComparer.Ordinal);
    /// <summary>Place -> trade goods keys for its Trader, with the source.</summary>
    private readonly Dictionary<string, (List<string> Keys, string Source)> _traderGoods = new(StringComparer.OrdinalIgnoreCase);

    private static string ItemNorm(string name)
    {
        string n = Norm(name);
        n = Regex.Replace(n, @"\b(lvl|level) ?(\d+)\b", "level $2");
        n = n.Replace("tabacco", "tobacco").Replace("timber felling", "timber felling").Replace("dyes", "dye");
        return n;
    }

    private bool HandHasGoods(string key) => _handGoods.TryGetProperty(key, out _) && !Curated.PricedByHandOnly.Contains(key);
    private bool HandHasProps(string key) => _handProps.TryGetProperty(key, out _);

    private void BuildItems()
    {
        foreach ((string key, string name) in _client.Names)
        {
            if (!HandHasGoods(key) && !HandHasProps(key)) continue;
            // a name shared with an item-mall NEW_ placeholder (the Sewing Kit NEW_010 and the sewing tool IDName00003705) is
            // the real article's: fan shop lists name the tool (rc10 integrity audit)
            string norm = ItemNorm(name);
            if (_knownItems.TryGetValue(norm, out string? had) && had.StartsWith("NEW_", StringComparison.Ordinal) && !key.StartsWith("NEW_", StringComparison.Ordinal))
                _knownItems[norm] = key;
            else _knownItems.TryAdd(norm, key);
        }
        var buyview = _client.Ini("ini/window/buyview.ini");
        foreach (var section in buyview.Sections)
        {
            if (!section.Name.StartsWith("IDName", StringComparison.OrdinalIgnoreCase)) continue;
            string? icon = section.Get("BaleIcon");
            Match number = Regex.Match(icon ?? "", @"(\d{6})");
            string? name = _client.Name(section.Name);
            if (!number.Success || name == null) continue;
            _bales.TryAdd(ItemNorm(name), (section.Name, int.Parse(number.Value)));
        }

        // Prices: the FAQ's observed buy prices (median over ports); levels from the wiki, else the bale icon tier.
        var prices = new Dictionary<string, List<int>>();
        var aliased = new Dictionary<string, int>();
        foreach (FanPort port in _faq?.Ports ?? new List<FanPort>())
            foreach (FanEntry good in port.Goods)
                if (good.Price is int p && FindBale(good.Name) is { } bale)
                {
                    // a good known by an alias has its own price, but does not move the prices guessed from its level
                    if (Curated.GoodsAliases.ContainsKey(good.Name)) { aliased.TryAdd(bale.Key, p); continue; }
                    if (!prices.TryGetValue(bale.Key, out List<int>? list)) prices[bale.Key] = list = new List<int>();
                    list.Add(p);
                }
        var levels = new Dictionary<string, int>();
        foreach (FanGood good in _fandom?.Goods ?? new List<FanGood>())
            if (FindBale(good.Name) is { } bale) levels.TryAdd(bale.Key, good.Level);
        int LevelOf(string key, int icon) => levels.TryGetValue(key, out int l) ? l : Math.Max(1, icon / 100 % 100);
        var perLevel = prices.GroupBy(p => LevelOf(p.Key, _bales.Values.First(b => b.Key == p.Key).Icon))
            .ToDictionary(g => g.Key, g => Median(g.SelectMany(x => x.Value).ToList()));

        foreach ((string key, int p) in aliased)
            if (prices.TryGetValue(key, out List<int>? others)) others.Add(p);
            else prices[key] = new List<int> { p };

        foreach ((string key, int icon) in _bales.Values.OrderBy(b => b.Key))
        {
            int level = LevelOf(key, icon);
            if (!HandHasGoods(key))
            {
                int price;
                string source;
                if (prices.TryGetValue(key, out List<int>? seen))
                {
                    price = Median(seen);
                    source = $"price: median of {seen.Count} FAQ buy price(s) [gamefaqs-vken85, medium]";
                }
                else if (Curated.BboGoodsPrices.TryGetValue(key, out price))
                {
                    source = "price: BBO trader shelf, checkpoint 20261225T0655Z [bbo-live], owner's decision 2026-12-25 (no 2007 price)";
                }
                else
                {
                    price = perLevel.TryGetValue(level, out int median) ? median : 30 + 45 * level;
                    source = $"price: estimated from level {level} [{(perLevel.ContainsKey(level) ? "FAQ median per level" : "formula 30+45*level")}, low]";
                }
                _goods[key] = new GoodsOut { Photo = icon - 10000, Price = price };
                _goodsSources[key] = $"buyview.ini bale icon {icon} -> photo {icon - 10000} (rule: hand-made goods); {source}; level {(levels.ContainsKey(key) ? "fandom" : "icon tier")}";
            }
            (int weight, string weightSource) = ResearchWeight(key, level);
            if (!HandHasProps(key))
                _itemProps[key] = new Dictionary<string, object> { ["Kind"] = 0, ["ItemType"] = 14, ["GoodsType"] = "Trade Goods", ["Weight"] = weight, ["Level"] = level };
            if (_goodsSources.ContainsKey(key)) _goodsSources[key] += "; " + weightSource;
        }

        BuildShipArmItems();

        // Trader stock per place: the FAQ goods list, else the wiki's source cities.
        foreach (FanPort port in _faq?.Ports ?? new List<FanPort>())
        {
            string? place = FindPlace(port.Name) ?? FindPlace(Curated.PlaceAliases.GetValueOrDefault(Norm(port.Name), port.Name));
            if (place == null)
            {
                _notes.Add($"FAQ port '{port.Name}' matches no scene group");
                continue;
            }
            List<string> keys = port.Goods.Select(g => FindBale(g.Name)?.Key).Where(k => k != null).Select(k => k!).Distinct().Take(6).ToList();
            if (keys.Count > 0) _traderGoods[place] = (keys, "gamefaqs-vken85 goods list [medium]");
            int missing = port.Goods.Count(g => FindBale(g.Name) == null);
            if (missing > 0) _notes.Add($"FAQ {port.Name}: {missing} good(s) not in buyview.ini: " + string.Join(", ", port.Goods.Where(g => FindBale(g.Name) == null).Select(g => g.Name)));
        }
        foreach (string place in _scenes.Values.Select(s => s.Place).Distinct())
        {
            if (_traderGoods.ContainsKey(place) || _fandom == null) continue;
            string wanted = Norm(place) == "alexander" ? "alexandria" : Norm(place);
            List<string> keys = _fandom.Goods.Where(g => g.Cities.Any(c => Norm(c) == wanted)).OrderBy(g => g.Level)
                .Select(g => FindBale(g.Name)?.Key).Where(k => k != null).Select(k => k!).Distinct().Take(6).ToList();
            if (keys.Count > 0) _traderGoods[place] = (keys, "fandom List of trade goods (source cities) [low-medium]");
        }
    }

    private (string Key, int Icon)? FindBale(string name)
    {
        string n = ItemNorm(TextFixes.Apply(Curated.GoodsAliases.GetValueOrDefault(name.Trim(), name)));
        if (_bales.TryGetValue(n, out var hit)) return hit;
        if (n.EndsWith("s") && _bales.TryGetValue(n[..^1], out hit)) return hit;
        if (_bales.TryGetValue(n + "s", out hit)) return hit;
        // "Lichee(Lychee)": the FAQ's second spelling
        int bracket = name.IndexOf('(');
        return bracket > 0 ? FindBale(name[..bracket]) : null;
    }

    private static int Median(List<int> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        return sorted.Count == 0 ? 0 : sorted[sorted.Count / 2];
    }

    /// <summary>Server shop view for an item (hand-made shops use 15 equipment, 17 items, 23 materials).</summary>
    private int ViewOf(string key)
    {
        string type = "";
        int kind = 0;
        if (_handProps.TryGetProperty(key, out JsonElement props))
        {
            if (props.TryGetProperty("GoodsType", out JsonElement t)) type = t.GetString() ?? "";
            if (props.TryGetProperty("Kind", out JsonElement k) && k.ValueKind == JsonValueKind.Number) kind = k.GetInt32();
        }
        return type switch
        {
            "Sword" or "Falchion" or "Axe" or "Gun" or "Tool" or "Clothes" or "Hat" or "Telescope" => 15,
            "Material" => 23,
            _ => kind == 2 ? 15 : 17,
        };
    }

    /// <summary>Maps fan shop entries to server item keys, grouped by view.</summary>
    private SortedDictionary<int, List<string>> ShopFrom(IEnumerable<FanEntry> entries, out int unmatched)
    {
        var shop = new SortedDictionary<int, List<string>>();
        unmatched = 0;
        foreach (FanEntry entry in entries)
        {
            string n = ItemNorm(entry.Name);
            if (!_knownItems.TryGetValue(n, out string? key) && !_knownItems.TryGetValue(n.TrimEnd('s'), out key))
            {
                unmatched++;
                continue;
            }
            int view = ViewOf(key);
            if (!shop.TryGetValue(view, out List<string>? list)) shop[view] = list = new List<string>();
            if (!list.Contains(key) && list.Count < 18) list.Add(key);
        }
        return shop;
    }
}
