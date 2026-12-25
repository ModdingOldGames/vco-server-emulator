using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Who walks in the suburb rhythm, how far and how fast (docs/monster-movement.md). The walk itself:
/// WorldDensityTests.Suburb_animals_wander_near_their_spawn_at_a_walk.</summary>
public sealed class SuburbWalkTests
{
    private const int OsloSuburb = 1001999, CreteInland = 1505999;
    private static readonly CombatRuleSet Rules = new();

    private static MonsterDefinition Monster(string name, int scene = OsloSuburb) => new() { Id = 1, Name = name, Scene = scene, Hp = 100 };

    [Fact]
    public void Peaceful_suburb_animals_roam_farther_and_aggressive_ones_do_not()
    {
        Assert.Equal(Rules.SuburbAnimalWanderRadius, Rules.RoamOf(Monster("Reindeer")));
        MonsterDefinition wolf = Monster("Wild Wolf");
        wolf.Aggressive = true;
        Assert.True(CombatRuleSet.SuburbWalker(wolf));
        Assert.Equal(Rules.MonsterWanderRadius, Rules.RoamOf(wolf));
        MonsterDefinition own = Monster("Goat");
        own.WanderRadius = 3f;
        Assert.Equal(3f, Rules.RoamOf(own));
        own.WanderRadius = -1f;
        Assert.Equal(0f, Rules.RoamOf(own));
    }

    [Fact]
    public void The_bellwethers_of_Alexandria_stay_closer_than_others()
    {
        Assert.Equal(9f, Rules.RoamOf(Monster("Bellwether", 1032999)));
        Assert.Equal(Rules.SuburbAnimalWanderRadius, Rules.RoamOf(Monster("Bellwether")));
    }

    [Fact]
    public void Islands_dungeons_guards_and_bosses_keep_the_old_rhythm()
    {
        Assert.False(CombatRuleSet.SuburbWalker(Monster("Pirate Swordsman", CreteInland)));
        Assert.False(CombatRuleSet.SuburbWalker(Monster("Goat", 1001003)));
        MonsterDefinition guard = Monster("Soldier"), boss = Monster("Wolf King");
        guard.Guard = true;
        boss.Boss = "x";
        Assert.False(CombatRuleSet.SuburbWalker(guard));
        Assert.False(CombatRuleSet.SuburbWalker(boss));
        Assert.Equal(Rules.MonsterWanderRadius, Rules.RoamOf(guard));
    }

    [Theory]
    [InlineData("Hare", 0.4f)]
    [InlineData("Hedgehog", 0.4f)]
    [InlineData("Goat", 1.2f)]
    [InlineData("Poison Dart Goblin", 1.5f)]
    [InlineData("Red Fox", 1.6f)]
    [InlineData("Reindeer", 1.8f)]
    [InlineData("Wild Wolf", 1.8f)]
    public void Small_kinds_walk_slower(string name, float speed) => Assert.Equal(speed, Rules.SuburbSpeedOf(Monster(name)));

    [Fact]
    public void A_monster_zone_reaches_as_far_as_the_animal_roams()
        => Assert.Equal(Rules.SuburbAnimalWanderRadius + Rules.AggroRadius + MonsterZones.Margin, MonsterZones.RadiusOf(Monster("Reindeer"), Rules));
}
