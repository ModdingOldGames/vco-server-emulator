using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Second gaps pass (research_2007/RESEARCH_GAPS2.md; tables data/game/research/gaps2_*): the land HP a 2007 guide prints
/// for the Hurricane Island 1F escorts, and the documented respawn of the 14 lured pirate bosses and the battlefield
/// flagships. Open-world land monster HP and respawn stay unpublished (formula HP, World.RespawnSeconds).
/// </summary>
public sealed class Gaps2Tests
{
    private readonly SeaCombatData _combat;

    public Gaps2Tests()
    {
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.Admin.AllAccountsAreAdmins = true; // GM / QA commands drive the test
        if (TestEnvironment.ClientPath != null) settings.ClientPath = TestEnvironment.ClientPath;
        _combat = SeaContent.Load(settings);
    }

    private static List<JsonElement> Spawns(string scene, string name)
    {
        string path = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "generated", "monsters.json");
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.GetProperty("Spawns").EnumerateArray()
            .Where(s => s.GetProperty("Scene").GetInt32().ToString() == scene && s.GetProperty("Name").GetString() == name)
            .Select(s => s.Clone()).ToList();
    }

    [Theory]
    [InlineData("Golden pirate mineworker", 30000)]
    [InlineData("Golden pirate supervisor", 60000)]
    public void Hurricane_first_floor_escorts_have_the_documented_HP(string name, int hp)
    {
        List<JsonElement> spawns = Spawns("1601020", name);
        Assert.NotEmpty(spawns);
        Assert.All(spawns, s => Assert.Equal(hp, s.GetProperty("Hp").GetInt32()));
        Assert.All(spawns, s => Assert.Contains("gaps2_land_monster_hp", s.GetProperty("Source").GetString()));
        // The boss itself keeps its 0.70 research HP (the 2007 guide agrees: about 300,000).
        Assert.Equal(300000, Spawns("1601020", "Taskmaster Rowan").Single().GetProperty("Hp").GetInt32());
    }

    [Theory]
    [InlineData("lured-barbarossa-ii", 20)]
    [InlineData("lured-emanuel-wynne", 25)]
    [InlineData("lured-william-dampier", 30)]
    [InlineData("lured-klaus-stortebeker", 35)]
    [InlineData("lured-thomas-tew", 40)]
    [InlineData("lured-murayama-toan", 50)]
    [InlineData("lured-william-kidd", 55)]
    public void Lured_pirate_bosses_return_on_their_documented_fixed_timer(string key, int minutes)
    {
        WorldShipSpawn spawn = _combat.WorldSpawns.Single(s => s.Key == key);
        Assert.Equal(minutes * 60, spawn.RespawnSeconds);
        Assert.Equal(0, spawn.RespawnMaxSeconds);
    }

    [Fact]
    public void Every_lured_boss_has_a_fixed_timer_between_20_and_55_minutes()
    {
        List<WorldShipSpawn> lured = _combat.WorldSpawns.Where(s => s.Key.StartsWith("lured-", StringComparison.Ordinal)).ToList();
        Assert.Equal(14, lured.Count);
        Assert.All(lured, s => Assert.InRange(s.RespawnSeconds, 20 * 60, 55 * 60));
        Assert.All(lured, s => Assert.Equal(0, s.RespawnMaxSeconds));
    }

    [Theory]
    [InlineData("blacksea-flagship")]
    [InlineData("baltic-flagship")]
    [InlineData("ryukyu-flagship")]
    [InlineData("gibraltar-flagship")]
    public void High_battlefield_flagships_return_within_90_to_120_minutes(string key)
    {
        WorldShipSpawn spawn = _combat.WorldSpawns.Single(s => s.Key == key);
        Assert.Equal(5400, spawn.RespawnSeconds);
        Assert.Equal(7200, spawn.RespawnMaxSeconds);
    }
}
