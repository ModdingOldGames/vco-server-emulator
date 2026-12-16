using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Seasonal event creatures fight as the 0.70 creature of their model: the Christmas elks (Reindeer, 3300026) are level 10,
/// passive and weak. The old level 30-40 elks hit for 80 and knocked out a level 7 player in Athens Suburb (Soldier96,
/// EVENT-02, rc6).
/// </summary>
[Collection("server")]
public sealed class EventMonsterTests
{
    private readonly ServerFixture _fixture;

    public EventMonsterTests(ServerFixture fixture) => _fixture = fixture;

    [ClientInstallFact]
    public void Christmas_elks_have_the_reindeer_stats_and_never_aggro()
    {
        var data = _fixture.Server!.Context.Data;
        GameEventDefinition christmas = data.Events.Find("christmas")!;
        MonsterDefinition reindeer = data.Monsters.Values.Where(m => m.Model == 3300026 && m.SummonedBy.Length == 0)
            .OrderBy(m => m.Level).ThenBy(m => m.Id).First();
        Assert.Equal(6, christmas.Monsters.Count);
        foreach (EventMonster elk in christmas.Monsters)
        {
            MonsterDefinition definition = data.Monsters[elk.Id];
            Assert.False(definition.Aggressive, $"{elk.Name} attacks on sight");
            Assert.Equal(reindeer.Level, definition.Level);
            Assert.Equal(reindeer.Attack, definition.Attack);
            Assert.Equal(reindeer.Hp, definition.Hp);
            Assert.True(definition.Level <= 15 && definition.Attack <= 20, $"{elk.Name}: Lv {definition.Level}, attack {definition.Attack}");
        }
    }
}
