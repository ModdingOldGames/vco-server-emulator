namespace OpenVCO.ContentGen;

/// <summary>
/// OpenVCO design decision (2026-12-13, not 0.70): NPC merchants do not sell what the gathering professions produce. Those
/// materials come from the bot economy (gathering bots list them at the auction house, market prices follow supply and
/// demand; docs/market-prices.md "Gatherables"). "Gatherable" here is:
/// <list type="bullet">
/// <item>every yield of a gathering node (resources.json Nodes: mining, timber felling, fishing, planting / collecting);</item>
/// <item>every product of a recipe of a gathering skill (smelted metals Pig Iron ... Black Gold, Level 1-10 Timber): a
/// gatherer makes them from the raw ore and logs without any crafting profession.</item>
/// </list>
/// Trade goods (ItemType 14: Fish, Olive, Coffee, Gold ... at the port traders' markets, view 21) are cargo that cannot change
/// hands between players, so the port markets keep them. Monster drops are not gatherables (combat loot). Runs after every
/// other shop step (the BBO live observations included), so no observed or copied list puts them back; NPCs still buy them
/// back at the usual sell-back price (the server's sale price does not depend on shop stock). Removed articles are listed in
/// the NPC's ShopSources.BotEconomy and summary.json "bot economy". Hand-made shops (data/game/npcs.json) follow the same rule
/// by hand; the server test GatherablesAreBotEconomyOnly checks both.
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

    private void ApplyBotEconomyGatherables()
    {
        SortedSet<string> gatherables = Gatherables();
        int shops = 0, removed = 0;
        var articles = new SortedSet<string>(StringComparer.Ordinal);
        foreach (NpcOut npc in _npcs.Where(n => n.Shop != null))
        {
            // copied stock shares its shelf lists between NPCs: each NPC gets fresh filtered lists
            var gone = new List<string>();
            foreach (int view in npc.Shop!.Keys.Where(v => v != TradeGoodsView).ToList())
            {
                List<string> shelf = npc.Shop[view];
                List<string> drop = shelf.Where(gatherables.Contains).ToList();
                if (drop.Count == 0) continue;
                npc.Shop[view] = shelf.Where(key => !gatherables.Contains(key)).ToList();
                gone.AddRange(drop.Select(key => _client.Name(key) ?? key));
                articles.UnionWith(drop);
            }
            if (gone.Count == 0) continue;
            shops++;
            removed += gone.Count;
            (npc.ShopSources ??= new Dictionary<string, string>())["BotEconomy"] =
                $"removed {string.Join(", ", gone)}: gatherables are bot-economy only (OpenVCO design 2026-12-13, not 0.70) [server]";
        }
        _notes.Add($"bot economy: {gatherables.Count} gatherable article(s) (node yields + gathering-skill products, trade goods kept at port markets); "
                   + $"{removed} shelf entr(ies) removed from {shops} NPC shop(s): {string.Join(", ", articles.Select(k => _client.Name(k) ?? k))}");
    }
}
