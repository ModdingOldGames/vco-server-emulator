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
        // the optional outfits and weapons keep the market they have without the setting: nobody trades on the merchant's dear price
        if (context.Data.Outfits is { } outfits) _shopItems.ExceptWith(outfits.Items.Concat(outfits.Weapons));
        _gatherables = Gatherables(context.Settings);
    }

    /// <summary>The gathering skills whose yields and recipe products are bot-economy only (docs/market-prices.md "Gatherables").</summary>
    public static readonly string[] GatheringSkills = ["SKILL_MINING", "SKILL_LUMBER", "SKILL_PLANTING", "SKILL_HALIEUTICS"];

    /// <summary>
    /// The gatherables (OpenVCO design, not 0.70): everything a gathering place gives (ResourceNode.Gives) and every product of a gathering skill's
    /// recipe (smelted metal, timber), trade goods (item type 14, port cargo) excluded. The bots supply them; the merchants
    /// that sold them in 0.70 / BBO sell them again (2026-12-17) at the BBO live NPC price (GoodsDefinition.ShopPrice), far
    /// over the bots' gatherable cap (Generator.BotEconomy070).
    /// </summary>
    public static HashSet<string> Gatherables(VoyageCentury.Core.Configuration.EmulatorSettings settings)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        GameplayData gameplay = GameplayData.For(settings);
        foreach (ResourceNode place in gameplay.GatherPlaces())
            foreach (NodeYield y in place.Gives) set.Add(y.Item);
        // a seed that grows nowhere wild gives no crop either; the others are sown and harvested
        set.UnionWith(OpenVCO.Bots.Knowledge.Crops070.All.Where(kind => set.Contains(kind.Seed)).Select(kind => kind.Crop));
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
    public long NpcBuyBack(string item) => NoResale(item) ? 0 : Math.Max(1, Data.SellBackOf(item));

    /// <summary>The starter clothes: a tailor sells them (ShopPrice), but no shop and no bot pays anything for them, so buying
    /// and selling them never earns silver.</summary>
    public bool NoResale(string item) => VoyageCentury.Core.Data.StarterClothes.Is(item);

    /// <summary>The value the market price starts from: the article's base price.</summary>
    public long Reference(string item) => Math.Max(1, ShopMade(item) ? NpcBuyBack(item)
        : CappedDrawing(item) ? Math.Max(NpcBuyBack(item), Math.Min(Data.PriceOf(item), DrawingWorth)) : Data.PriceOf(item));

    /// <summary>An article anybody can make cheaply of shop goods, for which a merchant pays the materials and a wage
    /// (GameData.ShopMadeCaps). A bot pays no more than that either, whether a shop sells the article or not and whatever its
    /// crafted bonus, or crafters would take to booths and the auction house what no merchant pays for any more.</summary>
    public bool ShopMade(string item) => Data.ShopMadeCaps.ContainsKey(item);

    /// <summary>A drawing no NPC shop sells: spoils of captains and bosses, quest rewards. Their base prices reach millions, so a
    /// bot values one no higher than a shop does (EconomyRules.CommandDrawingSellBack 0 switches this off too).</summary>
    public bool CappedDrawing(string item)
        => Data.Rules.Economy.CommandDrawingSellBack > 0 && !ShopSells(item) && (MarketPriceRules.IsCommandDrawing(item) || Recipes.IsDrawing(item));

    private RecipeBook Recipes => RecipeBook.For(_context.Settings);

    /// <summary>What a bot pays for one at least, if it is worth that: the price a shop's payment for a command weapon drawing is the
    /// usual share of (1,950).</summary>
    private long DrawingWorth => Data.Rules.Economy.CommandDrawingSellBack * 100L / Math.Max(1, Data.Rules.Economy.SellBackPercent);

    /// <summary>Voyage provisions (GoodsType Provision, Ammunition): bots never sell them at stalls or the auction house.</summary>
    public bool IsProvision(string item)
        => item == ClientSession.ProvisionItem || MarketPriceRules.IsProvisionType(ItemCatalog.Text(item, "GoodsType"));

    /// <summary>The highest lawful bot price for the article: for a gatherable the gatherable cap (twice the base price), and
    /// below the merchant's price when a merchant sells it (MarketPriceRules.UnderNpc: the bots undercut the merchant); for
    /// another shop article the premium cap; else long.MaxValue.</summary>
    public long Cap(string item)
        => ShopMade(item) || CappedDrawing(item) ? Reference(item) : UsualCap(item);

    private long UsualCap(string item)
        => IsGatherable(item) ? MarketPriceRules.GatherableCap(Reference(item), NpcSell(item))
            : ShopSells(item) ? MarketPriceRules.PremiumCap(NpcSell(item)) : long.MaxValue;

    /// <summary>A bot's asking price made lawful (premium or gatherable cap, NPC buy-back floor; the floor wins). A drawing no
    /// shop sells and an article made of shop goods it asks the full price for: bots pay little for one, and must not hand it on
    /// for that little.</summary>
    public long ClampAsk(string item, long ask)
        => ShopMade(item) ? Math.Max(Math.Min(ask, UsualCap(item)), Data.PriceOf(item))
            : CappedDrawing(item) ? Math.Max(ask, Data.PriceOf(item)) : Math.Max(Math.Min(ask, Cap(item)), Math.Max(1, NpcBuyBack(item)));

    /// <summary>
    /// Whether a bot pays <paramref name="price"/> for one piece: never over the premium cap of a shop article; for an article
    /// no shop sells, never over twice the market price [estimate] (a bot is not fooled by an absurd lot).
    /// </summary>
    public bool BotMayPay(string item, long price, double marketPrice)
        => !NoResale(item) && (Data.Outfits?.Sells(item) != true || price < Data.ShopPriceOf(item) * 9L / 10) && price <= Cap(item) && (Cap(item) != long.MaxValue || price <= Math.Max(2 * marketPrice, Reference(item) * 1.25));
}
