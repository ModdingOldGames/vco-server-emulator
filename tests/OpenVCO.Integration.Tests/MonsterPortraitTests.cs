using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// NPC-01: every monster's target frame shows a portrait. The portrait is TEXTURES/interface/icon/&lt;Photo&gt;.tga; ten 0.70
/// monster models have no icon, so MonsterPortraits lends them one (Sealed Firewolf Leader and Black Widow were empty).
/// </summary>
[Collection("server")]
public sealed class MonsterPortraitTests
{
    /// <summary>No picture fits yet (docs/backlog.md).</summary>
    private static readonly HashSet<int> Open = [3324246];
    private readonly ServerFixture _fixture;

    public MonsterPortraitTests(ServerFixture fixture) => _fixture = fixture;

    private static bool HasIcon(int id) =>
        Directory.EnumerateFiles(Path.Combine(TestEnvironment.ClientPath!, "resource", "TEXTURES", "interface", "icon"), id + ".*").Any();

    [Client070InstallFact]
    public void Every_monster_has_a_portrait()
    {
        Assert.NotNull(_fixture.Server);
        var monsters = _fixture.Server!.Context.Data.Monsters.Values;
        var empty = monsters.Where(m => !Open.Contains(m.Model) && !HasIcon(MonsterPortraits.Of(m.Model)))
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
            Assert.True(HasIcon(MonsterPortraits.Of(m.Model)), name);
        }
    }
}
