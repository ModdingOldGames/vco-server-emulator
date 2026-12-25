using System.Text.Json;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The third 0.70 research run (data/game/research-070/v3, docs/content-sources.md "0.70 research v3"): quest rewards from the
/// IGG Task Guide where ours were guessed (sourced ones kept, typo guard), story-chain stage rewards mapped in order, log
/// processing that never fails. Data only: reads the generated files.
/// </summary>
public sealed class Research070V3Tests
{
    private static JsonElement Load(string file)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "generated", file)));
        return document.RootElement.Clone();
    }

    private static Dictionary<int, JsonElement> Quests() => Load("quests.json").GetProperty("Quests").EnumerateArray().ToDictionary(q => q.GetProperty("Id").GetInt32());

    private static int Int(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;

    private static string Text(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    [Fact]
    public void Guessed_quest_rewards_take_the_task_guide_values_and_sourced_ones_stay()
    {
        Dictionary<int, JsonElement> quests = Quests();
        // Adventurer: "Maneuver" experience is ship Maneuverability (SHIP_MOVE), paid from the alliance payment rows since
        // 33e5c08 (Restore ... Adventurer Alliance progression), which replaced the v3 guess (SKILL_NAVIGATE).
        JsonElement expedition = quests[92401];
        Assert.Equal((6000, 1870, 70, "SHIP_MOVE"), (Int(expedition, "Gold"), Int(expedition, "Experience"), Int(expedition, "Reputation"), Text(expedition, "Skill")));
        Assert.Contains("exploration/alliance.csv", Text(expedition, "Source"));
        // A story quest still takes the Task Guide values (v3 #350).
        JsonElement galileo = quests[505];
        Assert.Equal((50000, 1000, 80, "SKILL_SPEECHCRAFT"), (Int(galileo, "Gold"), Int(galileo, "Experience"), Int(galileo, "Reputation"), Text(galileo, "Skill")));
        Assert.Contains("quests_found_v3", Text(galileo, "Source"));
        // Merchant 72401 pays eloquence and 10 baskets of Dates, no silver.
        JsonElement barter = quests[72401];
        Assert.Equal(0, Int(barter, "Gold"));
        Assert.Equal((3500, "SKILL_SPEECHCRAFT"), (Int(barter, "Experience"), Text(barter, "Skill")));
        JsonElement dates = Assert.Single(barter.GetProperty("RewardItems").EnumerateArray());
        Assert.Equal(("IDName00003427", 10), (Text(dates, "Name"), Int(dates, "Amount")));
        // Typo guard and ambiguous rows: unchanged.
        Assert.Equal(8_000_000, Int(quests[74102], "Gold"));   // guild-quests-070.csv: Snail's own site against IGG's 80,000,000
        Assert.DoesNotContain("quests_found_v3", Text(quests[85101], "Source"));
        // Every quest the pass touched still pays something.
        foreach (JsonElement q in quests.Values.Where(q => Text(q, "Source").Contains("_v3 #", StringComparison.Ordinal)))
            Assert.True(Int(q, "Gold") > 0 || Int(q, "Experience") > 0 || Int(q, "Reputation") > 0 || q.TryGetProperty("RewardItems", out _), $"quest {Int(q, "Id")} pays nothing");
    }

    [Fact]
    public void Story_chain_stage_rewards_land_on_the_chain_ids_in_order()
    {
        Dictionary<int, JsonElement> quests = Quests();
        // One stage over three ids: the last id pays it ("V+5000000 E+300000 AM Portugal+10").
        JsonElement dagama = quests[5200250];
        Assert.Equal((5_000_000, "SKILL_NAVIGATE", 10), (Int(dagama, "Experience"), Text(dagama, "Skill"), Int(dagama, "Amity")));
        Assert.Equal(300_000, dagama.GetProperty("SkillRewards").GetProperty("SKILL_SPEECHCRAFT").GetInt32());
        // Five stages over nine ids: the last stage on the last id.
        Assert.Equal(500_000, Int(quests[5041600], "Gold"));
        JsonElement report = Load("research070.json").GetProperty("WorldV3");
        Assert.True(report.GetProperty("Applied").GetProperty("quests").GetInt32() > 100);
        Assert.Contains(report.GetProperty("Chains").EnumerateArray(), c => Text(c, "Mapping").StartsWith("notes only", StringComparison.Ordinal));
    }

    [Fact]
    public void Log_processing_never_fails()
    {
        var timber = Load("recipes.json").GetProperty("Recipes").EnumerateArray().Where(r => Text(r, "Category") == "SKILL_LUMBER" && Text(r, "Source").Contains("log processing never fails", StringComparison.Ordinal)).ToList();
        Assert.Equal(10, timber.Count);
        Assert.All(timber, r => Assert.Equal(0, Int(r, "SuccessPercent")));
    }
}
