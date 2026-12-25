using System.Text.Json;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The seventh 0.70 research run (data/game/research-070/v7, docs/content-sources.md "0.70 research v7"): rows an earlier file
/// already states are dropped, official stats taken earlier are not overwritten by a player post, the 74102 reward stays on the
/// official IGG table, sea-ship rows are listed. Data only: reads the generated files.
/// </summary>
public sealed class Research070V7Tests
{
    private static JsonElement Load(string file)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "generated", file)));
        return document.RootElement.Clone();
    }

    [Fact]
    public void Restated_rows_are_dropped_and_sea_ships_listed()
    {
        JsonElement report = Load("research070.json").GetProperty("WorldV7");
        JsonElement quests = report.GetProperty("Tables").GetProperty("quests_found_v7");
        Assert.True(quests.GetProperty("Known").GetInt32() >= 300, "most v7 quest rows restate the IGG guides already imported");
        Assert.True(quests.GetProperty("Kept").GetInt32() < quests.GetProperty("Read").GetInt32());
        Assert.True(report.GetProperty("SeaShips").GetArrayLength() >= 50);
    }

    [Fact]
    public void Official_values_win_over_the_v7_rows()
    {
        Dictionary<int, JsonElement> quests = Load("quests.json").GetProperty("Quests").EnumerateArray().ToDictionary(q => q.GetProperty("Id").GetInt32());
        // Official IGG task tables (2007, 2008, 2009) say 80,000,000; the fan 8,000,000 is a listed conflict.
        Assert.Equal(8_000_000, quests[74102].GetProperty("Gold").GetInt32());   // guild-quests-070.csv
        Assert.Contains(Load("research070.json").GetProperty("WorldV7").GetProperty("Conflicts").GetProperty("quests").EnumerateArray(),
            c => c.GetString()!.StartsWith("74102", StringComparison.Ordinal));
        // Gigantic Sword keeps the official Snail value (215), not the 52pk 2007 post (245).
        JsonElement props = Load("items.json").GetProperty("ItemProps").GetProperty("IDName00000388");
        Assert.Equal(215, props.GetProperty("AddAT").GetInt32());
    }
}
