using System.Text.Json;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The RU forum 2007 research (data/game/research-070/ru-forum, docs/content-sources.md "RU forum 2007"): observed silver
/// replaces the interpolated ranges and anchors the silver-by-level estimate, sourced HP stays (differences are conflicts), the
/// shifted Merchant Guild order matches are corrected. Data only: reads the generated files.
/// </summary>
public sealed class Research070RuTests
{
    private static JsonElement Load(string file)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "generated", file)));
        return document.RootElement.Clone();
    }

    private static int Int(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;

    private static string Text(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    private static IEnumerable<JsonElement> Spawns(JsonElement monsters, string name)
    {
        foreach (JsonElement m in monsters.GetProperty("Spawns").EnumerateArray())
            if (Text(m, "Name") == name) yield return m;
    }

    [Fact]
    public void Forum_silver_replaces_interpolated_ranges_and_sourced_hp_stays()
    {
        JsonElement monsters = Load("monsters.json");
        JsonElement swordsman = Spawns(monsters, "Tomb Raider Swordsman").First();
        Assert.Equal((220, 260), (Int(swordsman, "Gold"), Int(swordsman, "GoldMax")));
        Assert.Contains("monsters_found_ru", Text(swordsman, "Source"));
        Assert.Equal(190, Int(swordsman, "Hp"));
        JsonElement stinky = Spawns(monsters, "Stinky Mummy").First();
        Assert.Equal((500, 550, 1035), (Int(stinky, "Gold"), Int(stinky, "GoldMax"), Int(stinky, "Hp")));
        // Re-fitted between the forum's level 29 anchor and the next Sina level, lower than before; since research v6 the Sina
        // 2005 monster table gives the bear its own range (283-330), which replaces the interpolation.
        JsonElement bear = Spawns(monsters, "Grizzly Bear").First();
        Assert.True(Int(bear, "Gold") < 332 && Int(bear, "Gold") > 210, $"bear silver {Int(bear, "Gold")}");
        Assert.Matches("RU forum 2007|v6 Sina 2005 monster table", Text(bear, "Source"));
        JsonElement report = Load("research070.json").GetProperty("RuForum");
        Assert.True(report.GetProperty("Conflicts").GetProperty("monsters").GetArrayLength() >= 10);
        Assert.Equal(3, report.GetProperty("SilverFit").GetProperty("Anchors").GetArrayLength());
    }

    [Fact]
    public void Shifted_merchant_guild_order_matches_are_corrected()
    {
        Dictionary<int, JsonElement> quests = Load("quests.json").GetProperty("Quests").EnumerateArray().ToDictionary(q => q.GetProperty("Id").GetInt32());
        Assert.Equal((150_000, 200_000, 100), (Int(quests[72608], "Gold"), Int(quests[72608], "Experience"), Int(quests[72608], "Reputation")));
        Assert.Equal((200_000, 220_000, 150), (Int(quests[72609], "Gold"), Int(quests[72609], "Experience"), Int(quests[72609], "Reputation")));
        Assert.Equal((1_500, 2_000, 10), (Int(quests[73201], "Gold"), Int(quests[73201], "Experience"), Int(quests[73201], "Reputation")));
        Assert.Contains("quests_found_ru", Text(quests[73201], "Source"));
        // A conflict with a sourced reward is kept: Purchase Olives stays on the 17173 line.
        Assert.Equal(900, Int(quests[72601], "Gold"));
    }
}
