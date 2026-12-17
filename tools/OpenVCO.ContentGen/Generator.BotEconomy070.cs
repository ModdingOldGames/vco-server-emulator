namespace OpenVCO.ContentGen;

/// <summary>
/// Gatherables at the NPC merchants (OpenVCO design, revised 2026-12-17; docs/market-prices.md "Gatherables"). "Gatherable":
/// <list type="bullet">
/// <item>every yield of a gathering node (resources.json Nodes: mining, timber felling, fishing, planting / collecting);</item>
/// <item>every product of a recipe of a gathering skill (smelted metals Pig Iron ... Black Gold, Level 1-10 Timber).</item>
/// </list>
/// Trade goods (ItemType 14, port cargo) are not gatherables. From 2026-12-13 to 2026-12-17 this pass stripped them from
/// every NPC shop (bot economy only). The user changed his mind: the merchants that sold them (0.70 lists, the BBO live
/// observations and the BBO-Wiki survey: every smith's 7 smelted metals and 7 timbers) sell them again, but at the BBO live
/// unit price (GoodsOut.ShopPrice, e.g. Pig Iron 2,000, Bronze 6,000, Level 1 Timber 2,000, about 20-50 x the 0.70 base
/// price), so the gathering bots can still undercut the merchant profitably. The base price (Price) stays the 0.70 value:
/// it is the NPC buy-back base (50 %) and the market's reference. A gatherable a merchant sells with no BBO price gets
/// an estimate (BBO ladder rule, see GatherableShopEstimate). A product of a crafting profession that is also a salvage
/// yield (Level 4 Cloth, a sewing product found when fishing) keeps its 0.70 price, like the rest of its ladder.
/// Notes: ShopSources.Gatherables per NPC, summary.json "gatherables".
/// </summary>
public sealed partial class Generator
{
    private static readonly string[] GatheringSkills = { "SKILL_MINING", "SKILL_LUMBER", "SKILL_PLANTING", "SKILL_HALIEUTICS" };
    private const int TradeGoodsItemType = 14;

    /// <summary>Articles the gathering professions produce (node yields and gathering-skill recipe products), trade goods excluded.</summary>
    private SortedSet<string> Gatherables()
    {
        var set = new SortedSet<string>(StringComparer.Ordinal);
        foreach (NodeOut node in _nodes) foreach (YieldOut y in node.Yields) set.Add(y.Item);
        foreach (RecipeOut recipe in _recipes.Where(r => GatheringSkills.Contains(r.Category))) set.Add(recipe.Name);
        set.RemoveWhere(key => ItemTypeOf(key) == TradeGoodsItemType);
        return set;
    }

    private int ItemTypeOf(string key)
    {
        if (_itemProps.TryGetValue(key, out Dictionary<string, object>? p) && p.TryGetValue("ItemType", out object? t))
            return Convert.ToInt32(t is System.Text.Json.JsonElement e ? e.GetInt32() : t, System.Globalization.CultureInfo.InvariantCulture);
        if (HandHasProps(key) && _handProps.GetProperty(key).TryGetProperty("ItemType", out System.Text.Json.JsonElement h)) return h.GetInt32();
        return 0;
    }

    /// <summary>[estimate] NPC price of a gatherable the survey never priced: the BBO smith ladders charge 2,000 silver per
    /// material level for smelted metal and timber (Pig Iron L1 2,000 ... Pure Silver L7 14,000), about 22-48 x the 0.70
    /// base; 25 x the base price, at least 2,000 per material level, is the same order.</summary>
    private int GatherableShopEstimate(string key)
    {
        int level = _itemProps.TryGetValue(key, out Dictionary<string, object>? p) && p.TryGetValue("Level", out object? l)
            ? Convert.ToInt32(l is System.Text.Json.JsonElement e ? e.GetInt32() : l, System.Globalization.CultureInfo.InvariantCulture) : 1;
        int basePrice = _goods.TryGetValue(key, out GoodsOut? g) ? g.Price : 10;
        return Math.Max(25 * basePrice, 2000 * Math.Max(1, level));
    }

    private void ApplyBotEconomyGatherables()
    {
        SortedSet<string> gatherables = Gatherables();
        var crafted = _recipes.Where(r => !GatheringSkills.Contains(r.Category)).Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
        var priced = new SortedDictionary<string, string>(StringComparer.Ordinal);
        int shops = 0;
        foreach (NpcOut npc in _npcs.Where(n => n.Shop != null))
        {
            var sold = npc.Shop!.Where(p => p.Key != TradeGoodsView).SelectMany(p => p.Value).Where(gatherables.Contains).Distinct().ToList();
            if (sold.Count == 0) continue;
            shops++;
            foreach (string key in sold) priced.TryAdd(key, "");
            (npc.ShopSources ??= new Dictionary<string, string>())["Gatherables"] =
                $"sells {string.Join(", ", sold.Select(k => _client.Name(k) ?? k))} at the BBO live NPC price (OpenVCO design 2026-12-17: gatherables sold again, priced so the bots can undercut) [bbo-live / estimate]";
        }
        // hand-made shops (data/game/npcs.json, Athens and the NPCs copied from it) sell some as well
        foreach (System.Text.Json.JsonElement npc in _handNpcs.EnumerateArray())
            if (npc.TryGetProperty("Shop", out System.Text.Json.JsonElement shop) && shop.ValueKind == System.Text.Json.JsonValueKind.Object)
                foreach (System.Text.Json.JsonProperty shelf in shop.EnumerateObject().Where(s => s.Name != TradeGoodsView.ToString()))
                    foreach (System.Text.Json.JsonElement item in shelf.Value.EnumerateArray())
                        if (item.GetString() is { } key && gatherables.Contains(key)) priced.TryAdd(key, "");
        int bbo = 0, estimated = 0, kept = 0;
        foreach (string key in priced.Keys.ToList())
        {
            if (!_goods.TryGetValue(key, out GoodsOut? goods))
            {
                // hand-made article (data/game/items.json): its ShopPrice is set there by hand
                priced[key] = _handGoods.TryGetProperty(key, out System.Text.Json.JsonElement hand) && hand.TryGetProperty("ShopPrice", out System.Text.Json.JsonElement sp)
                    ? $"{sp.GetInt32()} [hand-made items.json]" : "hand-made article WITHOUT ShopPrice in data/game/items.json";
                continue;
            }
            if (crafted.Contains(key)) { priced[key] = "crafting product: 0.70 price kept"; kept++; continue; }
            if (_bboSurveyPrice.TryGetValue(key, out int price) && price > goods.Price)
            {
                goods.ShopPrice = price;
                priced[key] = $"{price} [bbo-live survey]";
                bbo++;
            }
            else
            {
                goods.ShopPrice = GatherableShopEstimate(key);
                priced[key] = $"{goods.ShopPrice} [estimate]";
                estimated++;
            }
        }
        _notes.Add($"gatherables: {gatherables.Count} gatherable article(s); {priced.Count} sold by {shops} generated NPC shop(s) and the hand-made shops; NPC price "
                   + $"from the BBO survey for {bbo}, estimated for {estimated}, 0.70 price kept for {kept}: "
                   + string.Join(", ", priced.Select(p => $"{_client.Name(p.Key) ?? p.Key} {p.Value}")));
    }
}
