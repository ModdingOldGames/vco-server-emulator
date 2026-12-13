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

    private MarketPricing(ServerContext context)
    {
        _context = context;
        foreach (NpcDefinition npc in context.Data.Npcs.Values.Where(npc => npc.Shop != null && npc.Event.Length == 0))
            foreach (List<string> shelf in npc.Shop!.Values)
                _shopItems.UnionWith(shelf);
    }

    public static MarketPricing Of(ServerContext context) => All.GetValue(context, key => new MarketPricing(key));

    private GameData Data => _context.Data;

    /// <summary>Some NPC shop (not an event NPC) has the article on a shelf.</summary>
    public bool ShopSells(string item) => _shopItems.Contains(item);

    /// <summary>What an NPC shop sells the article for (0 = no NPC shop sells it).</summary>
    public long NpcSell(string item) => ShopSells(item) ? Math.Max(1, Data.PriceOf(item)) : 0;

    /// <summary>What an NPC shop pays for the article (the sell-back price; trade goods at a port market may pay more).</summary>
    public long NpcBuyBack(string item) => Math.Max(1, (long)Data.PriceOf(item) * Data.Rules.Economy.SellBackPercent / 100);

    /// <summary>The value the market price starts from: the article's base price.</summary>
    public long Reference(string item) => Math.Max(1, Data.PriceOf(item));

    /// <summary>Voyage provisions (GoodsType Provision, Ammunition): bots never sell them at stalls or the auction house.</summary>
    public bool IsProvision(string item)
        => item == ClientSession.ProvisionItem || MarketPriceRules.IsProvisionType(ItemCatalog.Text(item, "GoodsType"));

    /// <summary>The highest lawful bot price for the article (premium cap; long.MaxValue when no shop sells it).</summary>
    public long Cap(string item) => MarketPriceRules.PremiumCap(NpcSell(item));

    /// <summary>A bot's asking price made lawful (premium cap, NPC buy-back floor).</summary>
    public long ClampAsk(string item, long ask) => MarketPriceRules.ClampAsk(ask, NpcBuyBack(item), NpcSell(item));

    /// <summary>
    /// Whether a bot pays <paramref name="price"/> for one piece: never over the premium cap of a shop article; for an article
    /// no shop sells, never over twice the market price [estimate] (a bot is not fooled by an absurd lot).
    /// </summary>
    public bool BotMayPay(string item, long price, double marketPrice)
        => MarketPriceRules.MayPay(price, NpcSell(item)) && (ShopSells(item) || price <= Math.Max(2 * marketPrice, Reference(item) * 1.25));
}
