using System.Runtime.CompilerServices;
using OpenVCO.Bots.Knowledge;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Economy;

/// <summary>
/// The NPC side of a price, per article, as the server's own shops have it: what an NPC shop sells it for (its base price,
/// items.json Goods Price, when any NPC shop shelf lists it; 0 = no shop sells it), what an NPC shop pays for it (base price x
/// EconomyRules.SellBackPercent, 50 % [server rule, ClientSession.SalePrice]), the reference value the market price starts
/// from and is pulled around (the base price), and whether it is a voyage provision bots never sell. The hard rules on top
/// are OpenVCO.Bots.Knowledge.MarketPriceRules (docs/market-prices.md).
/// </summary>
public sealed class MarketPricing
{
    private static readonly ConditionalWeakTable<ServerContext, MarketPricing> All = new();
    private readonly ServerContext _context;
    private readonly HashSet<string> _shopItems = new(StringComparer.Ordinal);
    private readonly HashSet<string> _gatherables;

    private MarketPricing(ServerContext context)
    {
        _context = context;
        foreach (NpcDefinition npc in context.Data.Npcs.Values.Where(npc => npc.Shop != null && npc.Event.Length == 0))
            foreach (List<string> shelf in npc.Shop!.Values)
                _shopItems.UnionWith(shelf);
        _gatherables = Gatherables(context.Settings);
    }

    /// <summary>The gathering skills whose yields and recipe products are bot-economy only (docs/market-prices.md "Gatherables").</summary>
    public static readonly string[] GatheringSkills = ["SKILL_MINING", "SKILL_LUMBER", "SKILL_PLANTING", "SKILL_HALIEUTICS"];

    /// <summary>
    /// The gatherables (OpenVCO design, not 0.70): every yield of a gathering node and every product of a gathering skill's
    /// recipe (smelted metal, timber), trade goods (item type 14, port cargo) excluded. The bots supply them; the merchants
    /// that sold them in 0.70 / BBO sell them again (2026-12-17) at the BBO live NPC price (GoodsDefinition.ShopPrice), far
    /// over the bots' gatherable cap (Generator.BotEconomy070).
    /// </summary>
    public static HashSet<string> Gatherables(VoyageCentury.Core.Configuration.EmulatorSettings settings)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (ResourceNode node in GameplayData.For(settings).Nodes)
            foreach (NodeYield y in node.Yields) set.Add(y.Item);
        foreach (RecipeDefinition recipe in RecipeBook.For(settings).All.Where(r => GatheringSkills.Contains(r.Category)))
            set.Add(recipe.Name);
        set.RemoveWhere(item => ItemCatalog.Number(item, "ItemType") == VoyageCentury.Core.Protocol.Packets.SeaPackets.ItemTypeGoods);
        return set;
    }

    /// <summary>A gatherable: bots price it under the gatherable cap and under the merchant (MarketPriceRules.GatherableCap).</summary>
    public bool IsGatherable(string item) => _gatherables.Contains(item);

    public static MarketPricing Of(ServerContext context) => All.GetValue(context, key => new MarketPricing(key));

    private GameData Data => _context.Data;

    /// <summary>Some NPC shop (not an event NPC) has the article on a shelf.</summary>
    public bool ShopSells(string item) => _shopItems.Contains(item);

    /// <summary>What an NPC shop sells the article for (0 = no NPC shop sells it): its shop price (a gatherable's BBO live NPC
    /// price, else the base price).</summary>
    public long NpcSell(string item) => ShopSells(item) ? Math.Max(1, Data.ShopPriceOf(item)) : 0;

    /// <summary>What an NPC shop pays for the article (the sell-back price; trade goods at a port market may pay more).</summary>
    public long NpcBuyBack(string item) => Math.Max(1, (long)Data.PriceOf(item) * Data.Rules.Economy.SellBackPercent / 100);

    /// <summary>The value the market price starts from: the article's base price.</summary>
    public long Reference(string item) => Math.Max(1, Data.PriceOf(item));

    /// <summary>Voyage provisions (GoodsType Provision, Ammunition): bots never sell them at stalls or the auction house.</summary>
    public bool IsProvision(string item)
        => item == ClientSession.ProvisionItem || MarketPriceRules.IsProvisionType(ItemCatalog.Text(item, "GoodsType"));

    /// <summary>The highest lawful bot price for the article: for a gatherable the gatherable cap (twice the base price), and
    /// below the merchant's price when a merchant sells it (MarketPriceRules.UnderNpc: the bots undercut the merchant); for
    /// another shop article the premium cap; else long.MaxValue.</summary>
    public long Cap(string item)
        => IsGatherable(item) ? MarketPriceRules.GatherableCap(Reference(item), NpcSell(item))
            : ShopSells(item) ? MarketPriceRules.PremiumCap(NpcSell(item)) : long.MaxValue;

    /// <summary>A bot's asking price made lawful (premium or gatherable cap, NPC buy-back floor; the floor wins).</summary>
    public long ClampAsk(string item, long ask) => Math.Max(Math.Min(ask, Cap(item)), Math.Max(1, NpcBuyBack(item)));

    /// <summary>
    /// Whether a bot pays <paramref name="price"/> for one piece: never over the premium cap of a shop article; for an article
    /// no shop sells, never over twice the market price [estimate] (a bot is not fooled by an absurd lot).
    /// </summary>
    public bool BotMayPay(string item, long price, double marketPrice)
        => price <= Cap(item) && (Cap(item) != long.MaxValue || price <= Math.Max(2 * marketPrice, Reference(item) * 1.25));
}
