using VoyageCentury.Core.Data;
using VoyageCentury.Core.Population;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Every city is guarded by soldiers of its own culture, the same ones at its gates, posts, quays and suburb (GuardLooks).</summary>
[Collection("server")]
public sealed class GuardLooksTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly string[] Europe = ["north", "atlantic", "mediterranean"], Islam = ["ottoman", "maghreb", "arabia"];

    /// <summary>Whose soldier each model is, looked at one by one.</summary>
    private static readonly Dictionary<int, string[]> Home = new()
    {
        [3201011] = Europe, [3201043] = Europe, [3201044] = Europe, [3201046] = Europe, [3201047] = Europe,
        [3202010] = Islam, [3205009] = ["africa"], [3205130] = ["india"], [3206129] = ["southeast"],
        [3205024] = ["china"], [3205105] = ["korea"], [3205042] = ["japan"],
    };

    [Fact]
    public void No_guard_wears_the_uniform_of_another_culture()
    {
        var context = fixture.Server!.Context;
        int cities = 0;
        foreach (var city in context.Data.Monsters.Values.Where(m => m.Guard).GroupBy(m => m.Scene / 1000).OrderBy(g => g.Key))
        {
            int scene = city.Min(m => m.Scene);
            string culture = TownLife.CultureOf(context, city.Key * 1000 + 1);
            int[] looks = city.Select(m => m.Model).Distinct().ToArray();
            output.WriteLine($"{city.Key} {TownLife.CityOf(context, scene)} [{culture}] {string.Join(",", looks)} x{city.Count()}");
            if (city.Key is 1504 or 1505) continue; // the bandit camps of Corsica and Crete have their own men
            Assert.True(culture.Length > 0, $"group {city.Key} has guards but no culture in town-chatter.json");
            int look = Assert.Single(looks);
            Assert.True(Home.TryGetValue(look, out string[]? home), $"{look} in {city.Key}: whose soldier is this?");
            Assert.Contains(culture, home!);
            cities++;
        }
        Assert.True(cities >= 25, $"only {cities} guarded cities");
    }

    [Fact]
    public void Every_culture_has_its_soldier()
    {
        var rules = fixture.Server!.Context.Data.Rules.Pvp;
        var chatter = TownLife.Load(fixture.Server.Context.Settings.Resolve(Path.Combine("data", "game", "town-chatter.json")));
        foreach (string culture in chatter.Cities.Keys)
        {
            Assert.True(rules.GuardModelByCulture.TryGetValue(culture, out int look), culture);
            Assert.Contains(culture, Home[look]);
        }
    }
}
