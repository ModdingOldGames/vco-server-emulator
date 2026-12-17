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
