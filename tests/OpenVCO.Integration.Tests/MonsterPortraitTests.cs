using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// NPC-01: every monster's target frame shows a portrait. The portrait is TEXTURES/interface/icon/&lt;Photo&gt;.tga; where 0.70 has
/// none, MonsterPortraits lends the same creature's, or the client draws the model itself (its CreaturePortraits), which needs a
/// model file and a number of the people (32xxxxx) or creatures (33xxxxx).
/// </summary>
[Collection("server")]
public sealed class MonsterPortraitTests
{
    private readonly ServerFixture _fixture;

    public MonsterPortraitTests(ServerFixture fixture) => _fixture = fixture;

    private static bool HasIcon(int id) =>
        Directory.EnumerateFiles(Path.Combine(TestEnvironment.ClientPath!, "resource", "TEXTURES", "interface", "icon"), id + ".*").Any();

    /// <summary>The client's rule (CreaturePortraits.Creature), and the model's definition is there.</summary>
    private static bool Drawable(int model)
    {
        int series = model;
        while (series >= 10000000) series /= 10;
        return series / 100000 is 32 or 33 && File.Exists(Path.Combine(TestEnvironment.ClientPath!, "resource", "ini", "objects", model + ".ini"));
    }

    [Client070InstallFact]
    public void Every_monster_has_a_portrait()
    {
        Assert.NotNull(_fixture.Server);
        var monsters = _fixture.Server!.Context.Data.Monsters.Values;
        var drawn = monsters.Select(m => m.Model).Distinct().Where(model => !HasIcon(MonsterPortraits.Of(model))).ToList();
        Assert.All(drawn, model => Assert.Equal(model, MonsterPortraits.Of(model))); // the client draws the model of the creature itself
        Assert.Contains(3324246, drawn); // Mayan Grave Robber
        var empty = monsters.Where(m => drawn.Contains(m.Model) && !Drawable(m.Model))
            .GroupBy(m => m.Model).Select(g => $"{g.Key} {g.First().Name} (x{g.Count()})").ToList();
        Assert.True(monsters.Count > 1000);
        Assert.True(empty.Count == 0, "no portrait: " + string.Join(", ", empty));
    }

    [Client070InstallFact]
    public void Borrowed_portraits_exist_and_the_reported_ones_are_filled()
    {
        foreach ((int model, int photo) in MonsterPortraits.Borrowed)
        {
            Assert.False(HasIcon(model), $"{model} has its own icon now");
            Assert.True(HasIcon(photo), $"{model} borrows {photo}, which has no icon");
        }
        var monsters = _fixture.Server!.Context.Data.Monsters.Values;
        foreach (string name in new[] { "Sealed Firewolf Leader", "Black Widow" })
        {
            var m = monsters.First(x => x.Name == name);
            Assert.True(HasIcon(MonsterPortraits.Of(m.Model)) || Drawable(m.Model), name);
        }
    }
}
