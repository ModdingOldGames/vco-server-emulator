using VoyageCentury.Core.Data;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Ship and ship-equipment stats after the BBO-Wiki cross-reference (docs/research/bbo-wiki-crossref-ships.md): the 17173
/// class table grows with the tier where the sources say so, the tier 11-12 hulls carry the BBO rebuild-tooltip totals,
/// and every 0.70 ship equipment article (cannons, crafted cannons, rams, hooks, throwers, mines, balls, nets) has its stats.
/// </summary>
[Collection("server")]
public sealed class ShipStatsCrossrefTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public ShipStatsCrossrefTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ShipCatalogData Yard => ShipCatalog.Load(_fixture.Server!.Settings);

    private static int Drive(ShipClass c) => c.Triangular + c.Square + c.Oar;

    private static int Drive(ShipDefinition s) => s.Triangular + s.Square + s.Oar;

    [Client070InstallFact]
    public void Class_stats_grow_with_the_tier_in_every_class()
    {
        ShipCatalogData yard = Yard;
        for (int kind = 0; kind <= 2; kind++)
            for (int tier = 2; tier <= 10; tier++)
            {
                ShipClass low = yard.FindClass(kind, tier - 1)!, high = yard.FindClass(kind, tier)!;
                foreach ((string field, int a, int b) in new[]
                         {
                             ("hull", low.Hull, high.Hull), ("sail", low.Sail, high.Sail), ("sailors", low.Sailors, high.Sailors),
                             ("load", low.Load, high.Load), ("cannons", low.Cannons, high.Cannons), ("drive", Drive(low), Drive(high)),
                             ("turning", low.Turning, high.Turning), ("voyage", low.Voyage, high.Voyage), ("second skill", low.SecondSkill, high.SecondSkill),
                         })
                    Assert.True(b >= a, $"class {kind} tier {tier} {field} {b} below tier {tier - 1} ({a})");
            }
        // Every tier is a real step in hull, sail and load (17173 table = BBO tooltip totals).
        for (int kind = 0; kind <= 2; kind++)
            for (int tier = 2; tier <= 10; tier++)
                Assert.True(yard.FindClass(kind, tier)!.Hull > yard.FindClass(kind, tier - 1)!.Hull);
        // The oar-sail adventure ships (17173 浆推进力, BBO "Propeller Dynamic").
        Assert.Equal((25, 26), (yard.FindClass(2, 9)!.Oar, yard.FindClass(2, 10)!.Oar));
    }

    [Client070InstallFact]
    public void Tier_11_and_12_hulls_carry_the_BBO_totals_and_outgrow_tier_10()
    {
        ShipCatalogData yard = Yard;
        var tier11 = yard.Ships.Where(s => s.Tier == 11).ToList();
        Assert.Equal(3, tier11.Count);
        foreach (ShipDefinition ship in tier11)
        {
            ShipClass top = yard.FindClass(ship.Kind, 10)!;
            Assert.True(ship.Hull > top.Hull && ship.Sail > top.Sail && ship.Sailors > top.Sailors && ship.Cannons > top.Cannons && ship.Load > top.Load,
                $"{ship.Label} not above the tier-10 class {ship.Kind}");
            foreach (ShipDefinition flagship in yard.Ships.Where(s => s.Tier == 12 && s.Kind == ship.Kind))
                Assert.True(flagship.Hull > ship.Hull && flagship.Sail > ship.Sail, $"{flagship.Label} ({flagship.Model}) not above {ship.Label}");
        }
        ShipDefinition minglun = yard.Find(2011061)!;
        Assert.Equal((70000, 20000, 530, 154, 1800, 110, 15, 10, 105),
            (minglun.Hull, minglun.Sail, minglun.Sailors, minglun.Cannons, minglun.Load, minglun.Triangular, minglun.Oar, minglun.Turning, minglun.Voyage));
        Assert.Equal((0, 2, 2, 1), (yard.Find(2011064)!.Kind, yard.Find(2011065)!.Kind, yard.Find(2011067)!.Kind, yard.Find(2011068)!.Kind));
        Assert.Equal((850, 48), (yard.Find(2011069)!.Sailors, yard.Find(2011069)!.Cannons));
        Assert.Equal(100, yard.FindRebuild(12)!.AttributeLevel);
        foreach (ShipDefinition ship in yard.Ships.Where(s => s.Tier >= 11).OrderBy(s => s.Model))
            _output.WriteLine($"{ship.Model} {ship.Label} t{ship.Tier} k{ship.Kind}: hull {ship.Hull} sail {ship.Sail} crew {ship.Sailors} guns {ship.Cannons} load {ship.Load} drive {Drive(ship)} turn {ship.Turning}");
    }

    [Client070InstallFact]
    public void Every_cannon_has_complete_stats_and_the_crafted_series_exist()
    {
        SeaData sea = SeaNpcs.Load(_fixture.Server!.Settings);
        Assert.True(sea.Cannons.Count >= 66, $"{sea.Cannons.Count} cannons");
        foreach (CannonDefinition cannon in sea.Cannons)
        {
            Assert.InRange(cannon.Grade, 1, 10);
            // The pirate-boss cannons of seacombat.json (never sold, price 0) join this shared list once a server has started
            // (SeaWorld.AddBossCannons), so the price is checked for the cannons a shop sells.
            Assert.True(cannon.Attack > 0 && cannon.Range > 0 && cannon.ReloadSeconds > 0 && cannon.Weight > 0 && (cannon.Price > 0 || !cannon.Sold), cannon.Name);
            Assert.Contains(cannon.FireAngle, new[] { 45f, 60f, 90f, 160f });
        }
        // WikiHouse ShipItem/Cannon (IGG English, 2007): Remote / Dispersion / Dartling = the namelist's crafted
        // Cannon / Buckshot Cannon / Dartling Cannon series (XZB003001-030); the BBO yard tooltips agree.
        for (int level = 1; level <= 10; level++)
        {
            CannonDefinition remote = sea.FindCannon($"IDName_XZB0030{level:D2}")!, buckshot = sea.FindCannon($"IDName_XZB0030{10 + level:D2}")!,
                dartling = sea.FindCannon($"IDName_XZB0030{20 + level:D2}")!;
            Assert.Equal((level == 10 ? 21 : 10 + level, 225 + 25 * (level - 1), 45f, 9f, 5), (remote.Attack, (int)remote.Range, remote.FireAngle, remote.ReloadSeconds, remote.Weight));
            Assert.Equal((level == 10 ? 21 : 10 + level, 175 + 10 * (level - 1), 160f, 6f), (buckshot.Attack, (int)buckshot.Range, buckshot.FireAngle, buckshot.ReloadSeconds));
            Assert.Equal((level == 10 ? 15 : 4 + level, 175, 90f, 3f), (dartling.Attack, (int)dartling.Range, dartling.FireAngle, dartling.ReloadSeconds));
            foreach (CannonDefinition c in new[] { remote, buckshot, dartling })
                Assert.Equal((c.Attack, c.Grade, "Cannon"), (ItemCatalog.Number(c.Name, "AT"), ItemCatalog.Number(c.Name, "Level"), ItemCatalog.Text(c.Name, "GoodsType")));
        }
        Assert.Equal((200, 1000, 50000), (sea.FindCannon("IDName_XZB003001")!.Price, sea.FindCannon("IDName_XZB003012")!.Price, sea.FindCannon("IDName_XZB003025")!.Price));
        foreach (AmmunitionDefinition ball in sea.Ammunition)
            Assert.True(ball.Hull > 0 && ball.Sail > 0 && ball.Sailor > 0 && ball.Price > 0, ball.Name);
    }

    [Client070InstallFact]
    public void Rams_hooks_throwers_mines_and_nets_have_complete_stats()
    {
        GameData data = _fixture.Server!.Context.Data;
        var arms = ItemCatalog.Names.Where(k => ItemCatalog.Text(k, "GoodsType") is "Ram" or "Hook").ToList();
        Assert.True(arms.Count >= 40, $"{arms.Count} rams / hooks / throwers");
        foreach (string key in arms)
        {
            int level = ItemCatalog.Number(key, "Level");
            Assert.InRange(level, 1, 10);
            Assert.Equal(50, ItemCatalog.Number(key, "Weight"));
            Assert.True(ItemCatalog.Number(key, "DFGMax") > 0, key);
            Assert.True(data.Items.Goods.TryGetValue(key, out GoodsDefinition? goods) && goods.Price > 0, $"{key} has no price");
            if (ItemCatalog.Text(key, "GoodsType") == "Ram") Assert.Equal(new[] { 20, 22, 24, 26, 28, 30, 32, 34, 37, 40 }[level - 1], ItemCatalog.Number(key, "S/BumpPower"));
            else Assert.True(ItemCatalog.Number(key, "GrappleRange") > 0, key);
        }
        Assert.Equal(new[] { 35, 51, 75, 108, 153, 219, 339, 495, 714, 1002 },
            SeaWeapons.Throwers.Values.Where(t => t.Kind == "Fire").OrderBy(t => t.Level).Select(t => t.Amount).ToArray());
        Assert.Equal(new[] { 420, 720, 990, 1260, 1500, 1830, 2130, 2430, 2880, 3300 },
            SeaWeapons.Mines.Values.Where(m => m.Series == "Mechanical").OrderBy(m => m.Level).Select(m => m.Price).ToArray());
        Assert.All(SeaWeapons.Mines.Values, mine => Assert.True(mine.Damage > 0 && mine.Radius > 0 && mine.Price > 0, mine.Key));
        Assert.Equal((5, 250, 5, 350, 5, 500),
            (ItemCatalog.Number("IDName00003395", "Weight"), ItemCatalog.Number("IDName00003395", "DFGMax"), ItemCatalog.Number("S/Fishnet", "Weight"),
                ItemCatalog.Number("S/Fishnet", "DFGMax"), ItemCatalog.Number("IDName00003396", "Weight"), ItemCatalog.Number("IDName00003396", "DFGMax")));
    }
}
