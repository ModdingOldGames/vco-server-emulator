using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Monsters the English tables named the wrong way round, and the two maze skeletons with one trophy name
/// (docs/research/bbo-deep/land.md, checkpoint 20261225T0655Z; Generator.MonsterNames070.cs).
/// </summary>
[Collection("server")]
public sealed class LandNames1225Tests
{
    private readonly ServerFixture _fixture;

    public LandNames1225Tests(ServerFixture fixture) => _fixture = fixture;

    private List<MonsterDefinition> Named(string name)
    {
        var found = _fixture.Server!.Context.Data.Monsters.Values.Where(m => m.Name == name).ToList();
        Assert.NotEmpty(found);
        return found;
    }

    private List<string> Drops(MonsterDefinition m) => GameplayData.For(_fixture.Server!.Context.Settings).LootFor(m).Select(d => d.Item).ToList();

    [Theory]
    [InlineData("Striped Tiger", 115, "IDName00001028", "IDName00001030")]
    [InlineData("Spotted Tiger", 133, "IDName00001030", "IDName00001028")]
    public void Tigers_have_the_stats_and_the_hide_of_their_name(string name, int attack, string hide, string other)
    {
        var tigers = Named(name);
        // the leader of a treasure's guardians has elite stats
        Assert.All(tigers.Where(m => m.SummonedBy.Length == 0), m => Assert.Equal(attack, m.Attack));
        Assert.All(tigers, m => Assert.Contains(hide, Drops(m)));
        Assert.All(tigers, m => Assert.DoesNotContain(other, Drops(m)));
    }

    [Theory]
    [InlineData("Viking Axeman", 93, 1630, 3205049)]
    [InlineData("Viking Gunner", 92, 1380, 3205050)]
    public void Vikings_have_the_stats_of_their_weapon(string name, int attack, int hp, int model)
        => Assert.All(Named(name), m => Assert.Equal((attack, hp, model), (m.Attack, m.Hp, m.Model)));

    [Theory]
    [InlineData("Dry Skeleton", 1000040)]
    [InlineData("Skeleton Swordsman", 1000041)]
    [InlineData("Skeletal Swordsman", 1000046)]
    public void Maze_skeletons_drop_the_proof_of_their_own_discovery(string name, int discovery)
    {
        var context = _fixture.Server!.Context;
        string own = DiscoveryBook.For(context.Settings).ById[discovery].Item;
        string[] proofs = ["IDName00001004", "IDName00001005", "IDName00001010"];
        Assert.All(Named(name), m => Assert.Equal([own], Drops(m).Where(proofs.Contains)));
    }

    [Theory]
    [InlineData("Dry Mummy", 225, 23, 146, 31, 1000016)]
    [InlineData("Bewitched Mummy", 190, 27, 124, 29, 1000018)]
    public void Mummies_have_the_stats_and_the_bandage_of_their_name(string name, int hp, int attack, int hit, int dodge, int discovery)
    {
        string own = DiscoveryBook.For(_fixture.Server!.Context.Settings).ById[discovery].Item;
        string[] bandages = ["IDName00000980", "IDName00000981", "IDName00000982", "IDName00000983"];
        // the leader of a treasure's guardians has elite stats
        Assert.All(Named(name).Where(m => m.Hp <= 255), m => Assert.Equal((hp, attack, hit, dodge), (m.Hp, m.Attack, m.Hit, m.Dodge)));
        Assert.All(Named(name), m => Assert.Equal([own], Drops(m).Where(bandages.Contains)));
    }

    /// <summary>Each drops the trophy the discovery catalogue names for it and nobody else's (Generator.Trophies070).</summary>
    [Theory]
    [InlineData("Fox Devil", "Fox devil", 30)]
    [InlineData("Black Fox Spirit", "Black fox spirit", 30)]
    [InlineData("Original Fox Devil", "Original fox devil", 30)]
    [InlineData("Giant", "Giant", 60)]
    [InlineData("Giant Lord", "Giant Lord", 60)]
    [InlineData("Yellow Stone Golem", "Yellow Stone Golem", 60)]
    [InlineData("Green Stone Golem", "Green Stone Golem", 60)]
    [InlineData("Gorilla", "Gorilla", 60)]
    [InlineData("King Kong", "King Kong", 60)]
    [InlineData("Animated Stone Buddha", "Animated Stone Buddha", 60)]
    [InlineData("Animated Bronze Buddha", "Animated Bronze Buddha", 60)]
    [InlineData("Animated Buddha Guard", "Animated Buddhism Guard", 60)]
    [InlineData("Cannibal Champion", "Cannibal Champion", 60)]
    [InlineData("Cannibal Hero", "Cannibal Hero", 60)]
    [InlineData("Ghost Bat", "Ghost Bat", 60)]
    [InlineData("Rhinoceros", "Rhinoceros", 60)]
    [InlineData("Siren", "Syren", 60)]
    [InlineData("Siren Queen", "Syren Queen", 60)]
    [InlineData("Scimitar Golum", "Scimitar Golum", 60)]
    public void Monsters_drop_only_their_own_trophy(string name, string entry, int chance)
    {
        var context = _fixture.Server!.Context;
        var animals = DiscoveryBook.For(context.Settings).ById.Values.Where(d => d.Category == "animal").ToList();
        // the catalogue has a second Gorilla among the sea routes
        string own = Assert.Single(animals, d => d.Name == entry && d.Route == "land").Item;
        var trophies = animals.Select(d => d.Item).ToHashSet();
        Assert.All(Named(name), m => Assert.Equal([(own, chance)],
            GameplayData.For(context.Settings).LootFor(m).Where(d => trophies.Contains(d.Item)).Select(d => (d.Item, d.ChancePercent))));
    }

    [Fact]
    public void Fox_spirits_of_the_open_ground_drop_the_fairy_nail()
        => Assert.All(Named("Fox Spirit").Where(m => m.Loot == "research:Fox Spirit"), m =>
        {
            Assert.Contains("IDName00001046", Drops(m));
            Assert.DoesNotContain("IDName00001047", Drops(m));
        });

    /// <summary>The first proof comes with 8 % beside the spoils; the same kill's spoils hold no second one.</summary>
    [Client070InstallFact]
    public async Task A_kill_does_not_pay_its_trophy_twice()
    {
        ServerContext context = _fixture.Server!.Context;
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "ittrophy", Password = "secret", ClientVersion = ProtocolVersion.V070 });
        await client.JoinAsync("ittrophy");
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (context.World.Sync) session = context.World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals("ittrophy", StringComparison.OrdinalIgnoreCase));
            return session != null && client.World.Self.MoveCount > 0;
        }, TimeSpan.FromSeconds(10)), "not in the world");
        lock (context.World.Sync)
        {
            MonsterDefinition siren = Named("Siren")[0];
            LootDrop ear = GameplayData.For(context.Settings).LootFor(siren).Single(d => d.Item == "IDName00001037");
            int chance = ear.ChancePercent;
            try
            {
                ear.ChancePercent = 100;
                for (int kill = 0; kill < 2000 && session!.Owned(ear.Item) == 0; kill++)
                {
                    session.DiscoverCreature(siren);
                    // no proof yet: the spoils hold the trophy as ever
                    if (session.Owned(ear.Item) == 0) Assert.Contains(session.RollLoot(siren), d => d.Item == ear.Item);
                }
                Assert.Equal(1, session!.Owned(ear.Item));
                Assert.DoesNotContain(session.RollLoot(siren), d => d.Item == ear.Item);
                // the next kill's spoils are whole again
                session.DiscoverCreature(siren);
                Assert.Contains(session.RollLoot(siren), d => d.Item == ear.Item);
            }
            finally { ear.ChancePercent = chance; }
        }
    }
}
