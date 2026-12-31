using System.Globalization;
using System.Text;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// CRAFT-01 (2026-12-29): can silver be made without end by buying from merchants, making something and selling it to merchants?
/// Goes through every recipe over as many steps as it takes (fibre to cloth to coat), with higher materials standing in, at the
/// chance of a beginner and of a master, and through plain resale and the Split stunt. Bought trade goods are left out: they
/// stay in the ship's cabin, and the port market has its own rules. OPENVCO_CRAFT_AUDIT=folder writes the whole tables there.
/// </summary>
[Collection("server")]
public sealed class CraftMoneyTests(ServerFixture fixture, Xunit.Abstractions.ITestOutputHelper output)
{
    private GameData Data => fixture.Server!.Context.Data;
    private RecipeBook Book => RecipeBook.For(fixture.Server!.Settings);

    private static bool TradeGood(string item) => ItemCatalog.Number(item, "ItemType") == SeaPackets.ItemTypeGoods;

    private HashSet<string> Shelves() => Data.Npcs.Values.Where(n => n.Shop != null && n.Event.Length == 0).SelectMany(n => n.Shop!.Values).SelectMany(p => p)
        .Where(i => Data.Items.Goods.ContainsKey(i)).ToHashSet(StringComparer.Ordinal);

    /// <summary>What a merchant pays for a piece somebody made (0: nothing).</summary>
    private long Pays(string item) => MarketPricing.Of(fixture.Server!.Context).NoResale(item) ? 0 : Math.Max(1, Data.SellBackOf(item));

    private double Chance(RecipeDefinition r, bool master) => (master ? ShopMadePrices.BestChance(Book, r) : Book.Chance(r, r.SkillLevel)) / 100.0;

    /// <summary>The cheapest way to each article from merchants alone: its silver, the seconds of work in it, and the steps.</summary>
    private Dictionary<string, (double Silver, double Seconds, string Way)> Cheapest(bool master)
    {
        var best = Shelves().Where(i => !TradeGood(i)).ToDictionary(i => i, i => ((double)Math.Max(1, Data.ShopPriceOf(i)), 0.0, "bought"), StringComparer.Ordinal);
        for (int round = 0, changed = 1; changed > 0 && round < 40; round++)
        {
            changed = 0;
            foreach (RecipeDefinition r in Book.All)
                if (Make(r, best, master) is { } made && (!best.TryGetValue(r.Name, out var now) || made.Silver < now.Item1 * 0.999999)) { best[r.Name] = made; changed++; }
        }
        return best;
    }

    /// <summary>One piece made by this recipe out of the cheapest materials; null when one of them cannot be bought or made.</summary>
    private (double Silver, double Seconds, string Way)? Make(RecipeDefinition r, Dictionary<string, (double Silver, double Seconds, string Way)> best, bool master)
    {
        if (r.Ingredients.Count == 0) return null;
        double chance = Chance(r, master), loss = Book.FailureLossPercent(r), silver = 0, seconds = Book.Rules.CraftMilliseconds(r, master ? 1000 : r.SkillLevel) / 1000.0 + ShopMadePrices.PauseSeconds;
        var way = new List<string>();
        foreach (RecipeIngredient i in r.Ingredients)
        {
            var from = Book.HigherMaterials(i.Name).Prepend(i.Name).Where(best.ContainsKey).Select(n => (Name: n, best[n].Silver, best[n].Seconds, best[n].Way)).OrderBy(n => n.Silver).FirstOrDefault();
            if (from.Name == null) return null;
            double used = chance * i.Amount + (1 - chance) * Math.Floor(i.Amount * loss / 100);
            silver += used * from.Silver;
            seconds += used * from.Seconds;
            way.Add($"{i.Amount} {Data.NameOf(from.Name)} ({(from.Way == "bought" ? "bought" : "made")})");
        }
        double pieces = chance * Math.Max(1, r.Amount);
        return (silver / pieces, seconds / pieces, string.Join(" + ", way));
    }

    [Client070InstallFact]
    public void No_recipe_makes_silver_without_end()
    {
        var csv = new StringBuilder("who,item,name,skill,level,cost_each,pays_each,gain_each,seconds_each,gain_per_hour,limit_per_hour,over_limit,way\n");
        var over = new List<string>();
        int seen = 0;
        foreach (bool master in new[] { false, true })
        {
            var best = Cheapest(master);
            foreach (RecipeDefinition r in Book.All)
            {
                if (TradeGood(r.Name) || Make(r, best, master) is not { } made) continue;
                seen++;
                long pays = Pays(r.Name);
                double gain = pays - made.Silver, hour = gain * 3600 / made.Seconds, limit = ShopMadePrices.HourlyAt(Data.Rules.Economy, r.SkillLevel);
                bool bad = hour > limit * 1.01 + 1;
                if (bad) over.Add($"{(master ? "master" : "beginner")}: {Data.NameOf(r.Name)} ({r.Name}, {r.Category[6..]} {r.SkillLevel}) costs {made.Silver:N0}, brings {pays:N0}: {hour:N0} an hour, limit {limit:N0}: {made.Way}");
                csv.AppendLine(string.Join(',', master ? "master" : "beginner", r.Name, Cell(Data.NameOf(r.Name)), r.Category[6..], r.SkillLevel, N(made.Silver), pays, N(gain), N(made.Seconds), N(hour), N(limit), bad ? 1 : 0, Cell(made.Way)));
            }
        }
        Write("craft-money.csv", csv);
        foreach (string line in over) output.WriteLine(line);
        Assert.True(seen > 400, $"only {seen} recipes reckoned");
        Assert.True(over.Count == 0, $"{over.Count} recipes earn more than hunting at their level:\n" + string.Join("\n", over.Take(40)));
    }

    /// <summary>Straight resale, and Split: a coat bought or made, taken apart, its parts sold or used instead of bought ones.</summary>
    [Client070InstallFact]
    public void Nothing_bought_is_worth_more_sold_whole_or_in_parts()
    {
        var best = Cheapest(master: true);
        var over = new List<string>();
        var csv = new StringBuilder("item,name,cost,pays_full_price,parts_sold,parts_cost_otherwise\n");
        foreach ((string item, var way) in best)
        {
            bool bought = way.Way == "bought";
            long whole = MarketPricing.Of(fixture.Server!.Context).NoResale(item) ? 0 : Math.Max(1, Data.SellBackOf(item, fullPrice: bought));
            if (bought && whole > way.Silver) over.Add($"{Data.NameOf(item)} ({item}) is bought for {way.Silver:N0} and sold for {whole:N0}");
            if (RecordProgress.GearClass(item) is not (2 or 3)) continue;
            var parts = Parts(item);
            double sold = parts.Sum(p => (double)p.Amount * Pays(p.Item)), worth = parts.Sum(p => p.Amount * (best.TryGetValue(p.Item, out var b) ? b.Silver : Data.PriceOf(p.Item)));
            csv.AppendLine(string.Join(',', item, Cell(Data.NameOf(item)), N(way.Silver), whole, N(sold), N(worth)));
            if (sold > way.Silver) over.Add($"{Data.NameOf(item)} ({item}) costs {way.Silver:N0}, its parts sell for {sold:N0}");
        }
        Write("resale-and-split.csv", csv);
        foreach (string line in over) output.WriteLine(line);
        Assert.True(over.Count == 0, string.Join("\n", over.Take(40)));
    }

    /// <summary>As ClientSession.SplitParts.</summary>
    private List<(string Item, int Amount)> Parts(string article)
    {
        if (Book.ByName.TryGetValue(article, out RecipeDefinition? recipe) && recipe.Ingredients.Count > 0)
            return recipe.Ingredients.Select(i => (i.Name, Math.Max(1, i.Amount / 2))).ToList();
        int level = Math.Clamp(ItemCatalog.Number(article, "Level"), 1, 10);
        return Book.Families.TryGetValue("Cloth", out List<string>? cloth) && cloth.Count > 0 ? [(cloth[Math.Min(level, cloth.Count) - 1], 1)] : [];
    }

    /// <summary>Tables only: every made weapon, garment and hat beside the shop's of the same kind and level.</summary>
    [Client070InstallFact]
    public void Made_gear_beside_the_shops()
    {
        HashSet<string> shelves = Shelves();
        string[] stats = ["AddAT", "AddDF", "AddHitRatio", "AddDodgeRatio", "AddHP", "AddSP", "DFGMax"];
        string Of(string i) => string.Join(' ', stats.Where(s => ItemCatalog.Number(i, s) != 0).Select(s => $"{s}:{ItemCatalog.Number(i, s)}"));
        var csv = new StringBuilder("item,name,craft,craft_level,kind,need_skill,need_level,sex,itself_sold,main,shop_main,difference,stats,shop_item,shop_name,shop_stats,drawing_sold\n");
        int rows = 0;
        foreach (RecipeDefinition r in Book.All.Where(r => ItemQuality.BonusStat(r.Name).Length > 0).OrderBy(r => r.Category).ThenBy(r => r.SkillLevel))
        {
            string main = ItemQuality.BonusStat(r.Name);
            int kind = ItemCatalog.Number(r.Name, "Kind"), need = ItemCatalog.Number(r.Name, "NeedSkillLevel");
            string? shop = shelves.Where(i => ItemCatalog.Number(i, "Kind") == kind && ItemCatalog.Number(i, "NeedSkillLevel") == need && ItemCatalog.Text(i, "NeedSkill") == ItemCatalog.Text(r.Name, "NeedSkill")
                && ItemCatalog.NeedSex(i) == ItemCatalog.NeedSex(r.Name)).OrderByDescending(i => ItemCatalog.Number(i, main)).ThenBy(i => i, StringComparer.Ordinal).FirstOrDefault();
            int own = ItemCatalog.Number(r.Name, main), theirs = shop == null ? 0 : ItemCatalog.Number(shop, main);
            csv.AppendLine(string.Join(',', r.Name, Cell(Data.NameOf(r.Name)), r.Category[6..], r.SkillLevel, kind, ItemCatalog.Text(r.Name, "NeedSkill"), need, ItemCatalog.NeedSex(r.Name), shelves.Contains(r.Name) ? 1 : 0, own,
                shop == null ? "" : theirs, shop == null ? "" : own - theirs, Of(r.Name), shop ?? "", shop == null ? "" : Cell(Data.NameOf(shop)), shop == null ? "" : Of(shop), shelves.Contains(r.Drawing) ? 1 : 0));
            rows++;
        }
        Write("made-gear.csv", csv);
        Assert.True(rows > 150, $"{rows} made pieces");
    }

    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    private static string Cell(string text) => '"' + text.Trim().Replace("\"", "\"\"") + '"';

    private static void Write(string file, StringBuilder csv)
    {
        if (Environment.GetEnvironmentVariable("OPENVCO_CRAFT_AUDIT") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, file), csv.ToString());
    }
}
