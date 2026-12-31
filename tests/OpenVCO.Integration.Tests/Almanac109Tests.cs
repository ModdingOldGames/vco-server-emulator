using System.Text.Json;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Values taken from the fan "VCO Almanac" 1.09 (2008-09) by Generator.Almanac109 (data/game/research-070/almanac-109/
/// almanac_apply.csv, docs/research/almanac-109-crossref.md): each one is in the world, cites the Almanac row, and the
/// quests it touched stay completable.
/// </summary>
[Collection("server")]
public sealed class Almanac109Tests
{
    private const string Cite = "VCO Almanac 1.09 (2008)";
    private readonly ServerFixture _fixture;

    public Almanac109Tests(ServerFixture fixture) => _fixture = fixture;

    private static string Folder => Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "research-070", "almanac-109");

    private static List<Dictionary<string, string>> Rows(string file)
    {
        string[] lines = File.ReadAllLines(Path.Combine(Folder, file));
        string[] header = lines[0].Split(',');
        // the apply table's first columns (target, key, name, property, field, value, old) never hold commas or quotes
        return lines.Skip(1).Where(l => l.Length > 0).Select(l => l.Split(','))
            .Select(cells => header.Take(7).Select((h, i) => (h, v: i < cells.Length ? cells[i] : "")).ToDictionary(p => p.h, p => p.v)).ToList();
    }

    private static JsonElement Generated(string file)
        => JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "generated", file))).RootElement;

    [Fact]
    public void Every_applied_value_cites_its_Almanac_row()
    {
        if (!File.Exists(Path.Combine(Folder, "almanac_apply.csv"))) return;
        foreach (string line in File.ReadLines(Path.Combine(Folder, "almanac_apply.csv")).Skip(1))
        {
            Assert.Contains(Cite, line);
            Assert.Matches(@"\.data #\d+|BossCalculator\.xls", line);
        }
        // the parse covers the Almanac's data files: the inventory names every one
        string inventory = File.ReadAllText(Path.Combine(Folder, "inventory.csv"));
        foreach (string data in new[] { "Gegner.data", "Entdeckungen.data", "Piratenbosse.data", "Schmied.data", "Schneider.data", "Schmuck.data", "Staedte.data", "Personen.data" })
            Assert.Contains(data, inventory);
    }

    [ClientInstallFact]
    public void Almanac_values_are_in_the_generated_world()
    {
        Assert.NotNull(_fixture.Server);
        if (!File.Exists(Path.Combine(Folder, "almanac_apply.csv"))) return;
        var apply = Rows("almanac_apply.csv");
        // items: quest and exchange jewellery whose stats were a catalogue guess (e.g. Cursed Necklace HP 300 -> 500)
        foreach (var row in apply.Where(r => r["target"] == "item"))
            Assert.Equal(int.Parse(row["value"]), ItemCatalog.Number(row["key"], row["field"]));
        Assert.Equal(500, ItemCatalog.Number("EspRes000433", "AddMaxHP"));
        // monsters: kill EXP that was the level curve x5 (Guardian Firewolf: level, attack, defence, accuracy and dodge agree)
        var monsters = Generated("monsters.json").GetProperty("Spawns").EnumerateArray().ToList();
        foreach (var row in apply.Where(r => r["target"] == "monster" && r["field"] == "KillExp"))
        {
            var spawns = monsters.Where(m => m.GetProperty("Name").GetString() == row["key"]).ToList();
            Assert.NotEmpty(spawns);
            Assert.All(spawns, m => Assert.Equal(int.Parse(row["value"]), m.GetProperty("KillExp").GetInt32()));
            Assert.All(spawns, m => Assert.Contains(Cite, m.GetProperty("Source").GetString()));
        }
        // discoveries: a spot that was placed by rule moves to the Almanac's world-map coordinates
        var discoveries = Generated("discoveries.json").GetProperty("Discoveries").EnumerateArray().ToList();
        foreach (var row in apply.Where(r => r["target"] == "discovery"))
        {
            var d = discoveries.Single(x => x.GetProperty("Id").GetInt32().ToString() == row["key"]);
            string[] spot = row["value"].Split('|');
            Assert.Equal(float.Parse(spot[1]), d.GetProperty("X").GetSingle());
            Assert.Equal(float.Parse(spot[2]), d.GetProperty("Z").GetSingle());
        }
    }

    /// <summary>The Almanac's monster drop lists (Gegner.data "drop" and "auth_object"): every crossref row cites its row, and
    /// the decisions are the documented ones.</summary>
    [Fact]
    public void Drop_crossref_rows_cite_the_Almanac()
    {
        string path = Path.Combine(Folder, "crossref_drops.csv");
        if (!File.Exists(path)) return;
        string[] lines = File.ReadAllLines(path);
        Assert.True(lines.Length > 400, "the drop crossref covers the 146 Almanac monsters");
        foreach (string line in lines.Skip(1))
        {
            Assert.Contains(Cite, line);
            Assert.Matches(@",(confirmed|added|added \(applied\)|changed|changed \(applied\)|conflict|unmatched),", line);
        }
        // Black Bear: silver, map pieces and Leather level 5 confirmed; Tomb Raider Leader: the Pyramid Key and the scimitar
        Assert.Contains(lines, l => l.StartsWith("Black Bear,Black Bear,drop,Level5 Leather,Leather level 5,confirmed,", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("Black Bear,Black Bear,silver,", StringComparison.Ordinal) && l.Contains(",Coins,confirmed,"));
        Assert.Contains(lines, l => l.StartsWith("Black Bear,Black Bear,map pieces,", StringComparison.Ordinal) && l.Contains(",confirmed,"));
        Assert.Contains(lines, l => l.StartsWith("Tomb Raider Leader,Tomb Raider Leader,drop,Key of the Pyramid,Pyramid Key,confirmed,", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("Tomb Raider Leader,Tomb Raider Leader,drop,High-Level Sailor Scimitar,", StringComparison.Ordinal) && l.Contains(",confirmed,"));
        // the sea bosses' loot (Piratenbosse.data) is compared too
        Assert.Contains(File.ReadLines(Path.Combine(Folder, "crossref_sea_drops.csv")), l => l.StartsWith("lured-emanuel-wynne,Emanuel Wynne,drop,", StringComparison.Ordinal) && l.Contains("Musket"));
    }

    /// <summary>The drops in the generated world: a sample of monsters drops what the Almanac lists, every added article has
    /// item data and an [estimate] rate no higher than our own model (no inflated rare drops), none is a cash-shop article,
    /// keyword-guess tables the Almanac replaced are gone, map pieces come from every land monster, and the three sea bosses
    /// carry the Almanac's weapon.</summary>
    [ClientInstallFact]
    public void Almanac_drops_are_in_the_generated_world()
    {
        Assert.NotNull(_fixture.Server);
        if (!File.Exists(Path.Combine(Folder, "almanac_apply.csv"))) return;
        var spawns = Generated("monsters.json").GetProperty("Spawns").EnumerateArray().ToList();
        JsonElement tables = Generated("resources.json").GetProperty("LootTables");
        JsonElement items = Generated("items.json");
        string Table(string monster) => spawns.First(m => m.GetProperty("Name").GetString() == monster).GetProperty("Loot").GetString()!;
        List<(string Item, int Chance)> Loot(string table) => tables.GetProperty(table).EnumerateArray()
            .Select(d => (d.GetProperty("Item").GetString()!, d.GetProperty("ChancePercent").GetInt32())).ToList();
        bool HasData(string key) => items.GetProperty("Goods").TryGetProperty(key, out _) || items.GetProperty("ItemProps").TryGetProperty(key, out _)
            || items.GetProperty("ItemPropsResearch").TryGetProperty(key, out _);

        // Black Bear: Leather level 5 (namelist "Level5 Leather") and its paw, silver; Tomb Raider Leader: the Pyramid Key and
        // the High-Level Sailor Scimitar
        var bear = Loot(Table("Black Bear"));
        Assert.Contains(bear, d => d.Item == "IDName_CJ002175");
        Assert.Contains(bear, d => d.Item == "IDName00000987");
        Assert.True(spawns.First(m => m.GetProperty("Name").GetString() == "Black Bear").GetProperty("Gold").GetInt32() > 0, "Coins = silver");
        var leader = Loot(Table("Tomb Raider Leader"));
        Assert.Contains(leader, d => d.Item == "IDName00004510");
        Assert.Contains(leader, d => d.Item == "IDName00000399");
        // map pieces: every land monster (the Almanac lists them down to the level 1 Crab); the 1 % rate stays
        JsonElement rules = Generated("treasures.json").GetProperty("Rules");
        Assert.Equal(0, rules.GetProperty("LandPieceMinLevel").GetInt32());
        Assert.Equal(1.0, rules.GetProperty("LandPieceDropPercent").GetDouble());
        Assert.Equal((60, 4.4, 4), (rules.GetProperty("LandPieceHighLevel").GetInt32(), rules.GetProperty("LandPieceHighPercent").GetDouble(), rules.GetProperty("LandPieceAmount").GetInt32()));
        // owner 2026-12-30: two groups with a chance of their own (BBO: Pyramid 8 of 357 parcels; level 60 and up 17 of 385)
        Assert.Equal([2.0, 4.4], rules.GetProperty("LandPieceKinds").EnumerateArray().Select(k => k.GetProperty("Percent").GetDouble()));

        string noCashShop = File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "no-cash-shop.json"));
        var drops = Rows("almanac_apply.csv").Where(r => r["target"] == "drop").ToList();
        Assert.NotEmpty(drops);
        foreach (var row in drops)
        {
            string table = Table(row["key"]);
            var loot = Loot(table);
            Assert.All(spawns.Where(m => m.GetProperty("Name").GetString() == row["key"]), m =>
            {
                // an added strong monster has its kind's table with BBO's lower chance of weapons (MonsterDensity070.FurtherLoot)
                Assert.Contains(m.GetProperty("Loot").GetString(), new[] { table, table + ":further" });
                Assert.Contains(Cite, m.GetProperty("Source").GetString());
            });
            if (row["old"].Length > 0)
            {
                // the keyword guess (tier / model table) is replaced by a table holding only the Almanac's articles
                Assert.StartsWith("almanac:", table);
                Assert.DoesNotContain(loot, d => d.Item == "IDName00003637");
            }
            if (row["field"].Length == 0) continue;
            // the Almanac gives some monsters the trophy of their family (one skeleton head, one giant fragment, one ape ear, one
            // bell for all); they drop their own of the discovery catalogue (Generator.MonsterNames070.cs)
            string item = row["key"] switch
            {
                "Skeleton Swordsman" when row["field"] == "IDName00001004" => "IDName00001005",
                "Yellow Stone Golem" when row["field"] == "IDName00001017" => "IDName00001015",
                "Green Stone Golem" when row["field"] == "IDName00001017" => "IDName00001016",
                "Giant Lord" when row["field"] == "IDName00001017" => "IDName00001018",
                "Gorilla" when row["field"] == "IDName00001027" => "IDName00001026",
                "Animated Buddha Guard" when row["field"] == "IDName00001042" => "IDName00001044",
                _ => row["field"],
            };
            Assert.Contains(loot, d => d.Item == item && d.Chance == int.Parse(row["value"]));
            Assert.True(HasData(row["field"]), row["field"] + " has no item data");
            Assert.DoesNotContain(""" + row["field"] + """, noCashShop);
            // [estimate] rates: no higher than the BuildResearchLoot model (own part 60 %, other parts 30 %, boss gear 20 %)
            Assert.InRange(int.Parse(row["value"]), 1, 60);
            if (row["name"].StartsWith("High-Level", StringComparison.Ordinal)) Assert.InRange(int.Parse(row["value"]), 1, 20);
        }
        // every article of every Almanac-touched table exists in the item data
        foreach (string table in drops.Select(r => Table(r["key"])).Distinct())
            Assert.All(Loot(table), d => Assert.True(HasData(d.Item), $"{table}: {d.Item} has no item data"));

        // sea bosses (hand-made seacombat.json): the Almanac's Musket / Ordinary Sabre in a loot table of the boss's own
        JsonElement sea = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "seacombat.json"))).RootElement;
        foreach (var row in Rows("almanac_apply.csv").Where(r => r["target"] == "seadrop"))
        {
            JsonElement boss = sea.GetProperty("WorldSpawns").EnumerateArray().Single(w => w.GetProperty("Key").GetString() == row["key"]);
            string loot = boss.GetProperty("Loot").GetString()!;
            Assert.Contains(sea.GetProperty("Loot").GetProperty(loot).EnumerateArray(),
                d => d.GetProperty("Item").GetString() == row["field"] && d.GetProperty("ChancePercent").GetInt32() == int.Parse(row["value"]));
            Assert.Contains(Cite, boss.GetProperty("Source").GetString());
            Assert.True(HasData(row["field"]), row["field"] + " has no item data");
        }
    }

    [ClientInstallFact]
    public void Quests_with_Almanac_rewards_stay_completable()
    {
        if (!File.Exists(Path.Combine(Folder, "almanac_apply.csv"))) return;
        ServerContext context = _fixture.Server!.Context;
        QuestBook book = QuestBook.For(context.Settings);
        QuestCompletability check = QuestCompletability.Check(context.Settings, context.Data, book);
        var failing = check.Problems.Select(p => p.Quest).ToHashSet();
        foreach (var row in Rows("almanac_apply.csv").Where(r => r["target"] == "quest"))
        {
            QuestDefinition? quest = book.Find(int.Parse(row["key"]));
            Assert.NotNull(quest);
            if (row["field"] == "Gold") Assert.Equal(int.Parse(row["value"]), quest!.Gold);
            Assert.DoesNotContain(quest!.Id, failing);
        }
    }
}
