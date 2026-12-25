using System.Text;
using OpenVCO.Formats.Ui;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Data integrity after the BBO-Wiki / BBO live imports (rc10 player feedback: "i think bbo just added redundant non existing
/// data and screwed some things up (do we need an integrity test after bbo wiki export)"). Every article a player can get from
/// an NPC shelf (hand-made, generated, BBO live, the shipyard item tab), a monster or sea loot table, an offered quest or a
/// recipe is checked against the 0.70 client: its key in the 0.70 namelist, its picture in the install, a price on a shelf,
/// a model and stats for gear, materials sold that nothing uses, shop prices that override the 0.70 base, two articles of one
/// name on offer. The whole list goes to artifacts/bbo-integrity-audit.tsv (docs/research/bbo-integrity-audit.md reads it);
/// the assertions hold the classes that were cleaned up, so a later import that brings them back fails here.
/// </summary>
[Collection("server")]
public sealed class BboIntegrityAuditTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public BboIntegrityAuditTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private GameData Data => _fixture.Server!.Context.Data;

    /// <summary>One place an article is offered: "shop", "drop", "quest", "recipe" and where.</summary>
    private sealed record Offer(string Kind, string Where, string Key);

    /// <summary>One finding: check, the article, where it is offered, what is wrong.</summary>
    private sealed record Finding(string Check, string Key, string Name, string Where, string Detail);

    private static readonly string[] GearSlots = ["BodyType", "Hat", "RightHand", "LeftHand"];

    private static readonly string[] StatProperties =
    [
        "AddAT", "AddDF", "AddHitRatio", "AddDodgeRatio", "AddMaxHP", "AddMaxSP", "AddMaxLoad", "ReduceSailorDamage", "DFGMax",
    ];

    private HashSet<string> Namelist070()
    {
        var table = new UiTextTable();
        string path = Path.Combine(TestEnvironment.ClientPath!, "resource", "UI", "lang", "china", "mapped", "namelist.idres");
        Assert.True(File.Exists(path), "no 0.70 namelist at " + path);
        table.LoadIdres(path);
        return table.Entries.Select(pair => pair.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static bool PictureExists(int photo)
    {
        if (photo <= 0) return false;
        string textures = Path.Combine(TestEnvironment.ClientPath!, "resource", "TEXTURES");
        return new[] { "prop", Path.Combine("interface", "icon") }
            .Any(folder => new[] { ".tga.tx", ".bmp.tx" }.Any(ext => File.Exists(Path.Combine(textures, folder, photo + ext))));
    }

    private int Photo(string key) => Data.Items.Goods.ContainsKey(key) ? Data.PhotoOf(key) : ItemCatalog.Number(key, "Photo");

    /// <summary>Everything a player can be offered, with where it is offered.</summary>
    private List<Offer> Offers()
    {
        var settings = _fixture.Server!.Settings;
        var offers = new List<Offer>();
        foreach (NpcDefinition npc in Data.Npcs.Values.Where(npc => npc.Shop != null))
            foreach ((int view, List<string> shelf) in npc.Shop!)
                foreach (string item in shelf)
                    offers.Add(new Offer("shop", $"{npc.Id} {npc.Name}{(npc.Hidden.Length > 0 ? " (hidden)" : "")} view {view}", item));
        GameplayData gameplay = GameplayData.For(settings);
        foreach (int tier in gameplay.Shipyards.Select(yard => yard.MaxTier).Distinct())
            foreach (string item in ClientSession.YardItemShelf(Data, tier))
                offers.Add(new Offer("shop", $"shipyard item tab (yard tier {tier})", item));
        foreach ((string table, List<LootDrop> drops) in gameplay.LootTables)
            foreach (LootDrop drop in drops) offers.Add(new Offer("drop", "loot table " + table, drop.Item));
        foreach ((string table, List<SeaLootDrop> drops) in SeaContent.Load(settings).Loot)
            foreach (SeaLootDrop drop in drops) offers.Add(new Offer("drop", "sea loot " + table, drop.Item));
        // the captains of the traffic ships and smugglers draw one of four drawings of their level; three of the 40 were no
        // articles, and a draw that hit one gave nothing
        for (int level = 1; level <= 10; level++)
            foreach (string item in SeaWorld.CaptainDrawings(level)) offers.Add(new Offer("drop", "captain of level " + level, item));
        foreach (DrawingDrop drop in RecipeBook.For(settings).DrawingDrops)
            foreach (string item in drop.Drawings) offers.Add(new Offer("drop", "sea drawings " + drop.Target, item));
        QuestBook book = QuestBook.For(settings);
        foreach (QuestDefinition quest in book.Quests.Where(quest => !book.IsHidden(quest.Id)))
        {
            foreach (QuestItem item in quest.RewardItems.Concat(quest.GiveItems)) offers.Add(new Offer("quest", $"quest {quest.Id} {quest.Name} (reward)", item.Name));
            foreach (QuestItem item in quest.Requires) offers.Add(new Offer("quest", $"quest {quest.Id} {quest.Name} (hand-in)", item.Name));
            if (quest.Item.Length > 0) offers.Add(new Offer("quest", $"quest {quest.Id} {quest.Name} (hand-in)", quest.Item));
        }
        foreach (RecipeDefinition recipe in RecipeBook.For(settings).All)
        {
            offers.Add(new Offer("recipe", $"recipe {recipe.Category} (product)", recipe.Name));
            foreach (RecipeIngredient ingredient in recipe.Ingredients) offers.Add(new Offer("recipe", $"recipe {recipe.Name} {Data.NameOf(recipe.Name)} (material)", ingredient.Name));
        }
        return offers.Where(offer => offer.Key.Length > 0).ToList();
    }

    /// <summary>Articles something consumes: recipe materials and drawings, quest hand-ins, rebuild timber and metal.</summary>
    private HashSet<string> Consumed()
    {
        var settings = _fixture.Server!.Settings;
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (RecipeDefinition recipe in RecipeBook.For(settings).All)
        {
            foreach (RecipeIngredient ingredient in recipe.Ingredients) used.Add(ingredient.Name);
            if (recipe.Drawing.Length > 0) used.Add(recipe.Drawing);
        }
        foreach (QuestDefinition quest in QuestBook.For(settings).Quests)
        {
            foreach (QuestItem item in quest.Requires.Concat(quest.Targets)) used.Add(item.Name);
            if (quest.Item.Length > 0) used.Add(quest.Item);
        }
        ShipCatalogData yard = ShipCatalog.Load(settings);
        used.UnionWith(yard.Rules.Timber);
        used.UnionWith(yard.Rules.Metal);
        return used;
    }

    /// <summary>
    /// Unknown articles kept on the backlog (docs/research/bbo-integrity-audit.md); a new unknown article fails the test. Empty
    /// since rc10: the navy uniform drawings (IDName_XDJ001085-1088) and the Vice Admiral Command Sword drawing (IDName_XDJ001017)
    /// left the sea loot tables, because the 0.70 install has no goods row, props or makingitem.ini recipe for them.
    /// </summary>
    private static readonly HashSet<string> UnknownBacklog = new(StringComparer.Ordinal);

    private List<Finding> Audit()
    {
        HashSet<string> namelist = Namelist070();
        // ship cannons: seanpcs.json Cannons and the boss cannons seacombat.json adds (SeaCombatData.Cannons), with their photos
        Dictionary<string, int> cannons = SeaNpcs.Load(_fixture.Server!.Settings).Cannons.Concat(SeaContent.Load(_fixture.Server!.Settings).Cannons)
            .GroupBy(cannon => cannon.Name).ToDictionary(g => g.Key, g => g.First().Photo, StringComparer.Ordinal);
        List<Offer> offers = Offers();
        HashSet<string> consumed = Consumed();
        var findings = new List<Finding>();
        void Add(string check, string key, string where, string detail) => findings.Add(new Finding(check, key, Data.NameOf(key), where, detail));

        foreach (var group in offers.GroupBy(offer => offer.Key))
        {
            string key = group.Key;
            string where = string.Join("; ", group.Select(offer => offer.Where).Distinct().Take(4)) + (group.Select(offer => offer.Where).Distinct().Count() > 4 ? "; ..." : "");
            string kinds = string.Join(",", group.Select(offer => offer.Kind).Distinct().Order());
            // sea cannons (the BOSS Class guns) are defined in seacombat.json Cannons, with their own picture
            // a 0.70 namelist article only a recipe makes or takes carries the recipe's picture (RecipeDefinition.Photo)
            bool known = Data.Items.Goods.ContainsKey(key) || ItemCatalog.Find(key) != null || cannons.ContainsKey(key)
                || (namelist.Contains(key) && group.All(offer => offer.Kind == "recipe"));
            if (!known)
            {
                Add("unknown article", key, where, kinds + ": no goods row and no item properties" + (UnknownBacklog.Contains(key) ? " (backlog)" : ""));
                continue;
            }
            if (!namelist.Contains(key)) Add("not in the 0.70 namelist", key, where, kinds);
            int photo = Photo(key) is > 0 and var own ? own
                : cannons.GetValueOrDefault(key) is > 0 and var gun ? gun
                : RecipeBook.For(_fixture.Server!.Settings).ByName.GetValueOrDefault(key)?.Photo ?? 0;
            if (!PictureExists(photo)) Add("no picture", key, where, $"{kinds}: photo {photo} is not in the install");
            string goods = ItemCatalog.Text(key, "GoodsType");
            string wear = ItemCatalog.Text(key, "WearProp");
            if (GearSlots.Contains(wear) && ItemCatalog.Number(key, "WearModel") <= 0 && ItemCatalog.Number(key, "WearModelF") <= 0)
                Add("gear without a model", key, where, $"{kinds}: {goods} worn on {wear} has no WearModel");
            if (wear.Length > 0 && !StatProperties.Any(property => ItemCatalog.Number(key, property) != 0))
                Add("gear without stats", key, where, $"{kinds}: {goods} worn on {wear} has no stat");
            bool sold = group.Any(offer => offer.Kind == "shop");
            if (!sold) continue;
            if (Data.ShopPriceOf(key) <= 0) Add("sold without a price", key, where, "shop price " + Data.ShopPriceOf(key));
            if (goods is "Material" or "Ship Part" && !consumed.Contains(key))
                Add("sold but nothing uses it", key, where, goods + ": no recipe, quest or rebuild consumes it");
            if (Data.Items.Goods.TryGetValue(key, out GoodsDefinition? row) && row.ShopPrice > 0)
                Add("shop price over the 0.70 base", key, where, $"{goods}: shop {row.ShopPrice} vs base {row.Price} ({(row.Price > 0 ? row.ShopPrice / (double)row.Price : 0):0.#}x)");
        }

        // two articles of one name on offer (BBO live names matched to a second 0.70 key, or a hand-made copy)
        foreach (var same in offers.Where(offer => offer.Kind == "shop").Select(offer => offer.Key).Distinct()
                     .GroupBy(key => Data.NameOf(key).Trim().ToLowerInvariant()).Where(g => g.Count() > 1))
            foreach (string key in same)
                Add("duplicate name on sale", key, string.Join(" / ", same), "the same name is sold under " + same.Count() + " keys");
        return findings;
    }

    [Client070InstallFact]
    public void Integrity_report_of_every_offered_article()
    {
        Assert.NotNull(_fixture.Server);
        List<Finding> findings = Audit();
        var tsv = new StringBuilder("check\tkey\tname\twhere\tdetail\n");
        foreach (Finding f in findings.OrderBy(f => f.Check, StringComparer.Ordinal).ThenBy(f => f.Key, StringComparer.Ordinal))
            tsv.Append(f.Check).Append('\t').Append(f.Key).Append('\t').Append(f.Name).Append('\t').Append(f.Where).Append('\t').Append(f.Detail).Append('\n');
        string folder = Path.Combine(TestEnvironment.RepositoryRoot, "artifacts");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "bbo-integrity-audit.tsv"), tsv.ToString());
        foreach (var check in findings.GroupBy(f => f.Check).OrderBy(g => g.Key, StringComparer.Ordinal))
            _output.WriteLine($"{check.Key}: {check.Count()}");
    }

    [Client070InstallFact]
    public void Every_offered_article_is_known_and_every_article_on_sale_has_a_picture_and_a_price()
    {
        Assert.NotNull(_fixture.Server);
        var bad = Audit().Where(f => (f.Check == "unknown article" && !UnknownBacklog.Contains(f.Key)) || f.Check == "sold without a price"
            || (f.Check == "no picture" && f.Detail.Contains("shop", StringComparison.Ordinal))).ToList();
        Assert.True(bad.Count == 0, string.Join("\n", bad.Select(f => $"{f.Check}: {f.Key} {f.Name} ({f.Where}) {f.Detail}")));
    }

    [Client070InstallFact]
    public void No_shop_sells_the_item_mall_Sewing_Kit()
    {
        Assert.NotNull(_fixture.Server);
        // rc10 audit: NEW_010 "Sewing Kit" (the 0.70 namelist's item-mall NEW_ series, a hand-made level-1 placeholder) sat on
        // ~50 Items Store / Tailor shelves beside the real Sewing Kit tool IDName00003705 of the same name; nothing uses it
        var sellers = Data.Npcs.Values.Where(npc => npc.Shop != null && npc.Shop.Values.Any(stock => stock.Contains("NEW_010")))
            .Select(npc => $"{npc.Id} {npc.Name}").ToList();
        Assert.True(sellers.Count == 0, string.Join(", ", sellers));
    }

    [Client070InstallFact]
    public void No_shop_sells_masts_or_helms_that_nothing_uses()
    {
        Assert.NotNull(_fixture.Server);
        // rc10 "the mast and sail thing still in the shop although its not needed": Ship Building products, no 0.70 shop
        var sold = Audit().Where(f => f.Check == "sold but nothing uses it" && ItemCatalog.Text(f.Key, "GoodsType") == "Ship Part").ToList();
        Assert.True(sold.Count == 0, string.Join("\n", sold.Select(f => $"{f.Key} {f.Name}: {f.Where}")));
    }
}
